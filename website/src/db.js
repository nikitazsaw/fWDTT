'use strict';

const fs = require('node:fs');
const path = require('node:path');
const { DatabaseSync } = require('node:sqlite');

const SCHEMA = `
PRAGMA foreign_keys = ON;

CREATE TABLE IF NOT EXISTS users (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  email TEXT NOT NULL UNIQUE,
  password_hash TEXT NOT NULL,
  name TEXT NOT NULL DEFAULT '',
  role TEXT NOT NULL DEFAULT 'user',
  telegram_chat_id TEXT NOT NULL DEFAULT '',
  failed_attempts INTEGER NOT NULL DEFAULT 0,
  locked_until INTEGER NOT NULL DEFAULT 0,
  created_at INTEGER NOT NULL,
  updated_at INTEGER NOT NULL
);

CREATE TABLE IF NOT EXISTS sessions (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  user_id INTEGER NOT NULL REFERENCES users(id) ON DELETE CASCADE,
  token_hash TEXT NOT NULL UNIQUE,
  csrf_token TEXT NOT NULL,
  created_at INTEGER NOT NULL,
  expires_at INTEGER NOT NULL,
  ip TEXT NOT NULL DEFAULT '',
  user_agent TEXT NOT NULL DEFAULT ''
);
CREATE INDEX IF NOT EXISTS idx_sessions_user ON sessions(user_id);

CREATE TABLE IF NOT EXISTS payments (
  id TEXT PRIMARY KEY,
  user_id INTEGER NOT NULL REFERENCES users(id) ON DELETE CASCADE,
  provider TEXT NOT NULL DEFAULT 'yookassa',
  provider_payment_id TEXT UNIQUE,
  amount_kopecks INTEGER NOT NULL,
  currency TEXT NOT NULL DEFAULT 'RUB',
  status TEXT NOT NULL DEFAULT 'creating',
  plan_id TEXT NOT NULL DEFAULT 'premium',
  confirmation_url TEXT NOT NULL DEFAULT '',
  idempotence_key TEXT NOT NULL UNIQUE,
  created_at INTEGER NOT NULL,
  updated_at INTEGER NOT NULL,
  paid_at INTEGER,
  description TEXT NOT NULL DEFAULT '',
  metadata TEXT NOT NULL DEFAULT '{}'
);
CREATE INDEX IF NOT EXISTS idx_payments_user ON payments(user_id, created_at DESC);

CREATE TABLE IF NOT EXISTS subscriptions (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  user_id INTEGER NOT NULL UNIQUE REFERENCES users(id) ON DELETE CASCADE,
  token TEXT NOT NULL UNIQUE,
  plan_id TEXT NOT NULL DEFAULT 'premium',
  status TEXT NOT NULL DEFAULT 'inactive',
  started_at INTEGER,
  expires_at INTEGER,
  last_payment_id TEXT,
  created_at INTEGER NOT NULL,
  updated_at INTEGER NOT NULL
);

CREATE TABLE IF NOT EXISTS webhook_events (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  provider TEXT NOT NULL,
  event_type TEXT NOT NULL,
  provider_payment_id TEXT NOT NULL,
  payload_hash TEXT NOT NULL,
  received_at INTEGER NOT NULL,
  UNIQUE(provider, event_type, provider_payment_id, payload_hash)
);

CREATE TABLE IF NOT EXISTS support_tickets (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  user_id INTEGER REFERENCES users(id) ON DELETE SET NULL,
  name TEXT NOT NULL,
  email TEXT NOT NULL,
  subject TEXT NOT NULL,
  message TEXT NOT NULL,
  status TEXT NOT NULL DEFAULT 'new',
  created_at INTEGER NOT NULL
);

CREATE TABLE IF NOT EXISTS notifications (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  channel TEXT NOT NULL DEFAULT 'telegram',
  kind TEXT NOT NULL,
  chat_id TEXT NOT NULL,
  text TEXT NOT NULL,
  status TEXT NOT NULL DEFAULT 'pending',
  attempts INTEGER NOT NULL DEFAULT 0,
  last_error TEXT NOT NULL DEFAULT '',
  created_at INTEGER NOT NULL,
  sent_at INTEGER
);
CREATE INDEX IF NOT EXISTS idx_notifications_status ON notifications(status, created_at);
`;

function openDatabase(dbPath) {
  if (dbPath !== ':memory:') {
    fs.mkdirSync(path.dirname(dbPath), { recursive: true });
  }
  const db = new DatabaseSync(dbPath);
  db.exec('PRAGMA journal_mode = WAL; PRAGMA busy_timeout = 5000;');
  db.exec(SCHEMA);
  return db;
}

function nowSeconds() {
  return Math.floor(Date.now() / 1000);
}

function createUser(db, { email, passwordHash, name, role = 'user' }, now = nowSeconds()) {
  const info = db.prepare(
    'INSERT INTO users (email, password_hash, name, role, created_at, updated_at) VALUES (?, ?, ?, ?, ?, ?)'
  ).run(email, passwordHash, name, role, now, now);
  const userId = Number(info.lastInsertRowid);
  db.prepare(
    'INSERT INTO subscriptions (user_id, token, plan_id, status, created_at, updated_at) VALUES (?, ?, ?, ?, ?, ?)'
  ).run(userId, require('./security').randomToken(32), 'premium', 'inactive', now, now);
  return getUserById(db, userId);
}

function publicUser(row) {
  if (!row) return null;
  return {
    id: row.id,
    email: row.email,
    name: row.name,
    role: row.role,
    telegramChatId: row.telegram_chat_id,
    createdAt: row.created_at
  };
}

function getUserById(db, id) {
  return db.prepare('SELECT * FROM users WHERE id = ?').get(id) || null;
}

function getUserByEmail(db, email) {
  return db.prepare('SELECT * FROM users WHERE email = ?').get(email) || null;
}

function updateUserProfile(db, userId, { name, telegramChatId }, now = nowSeconds()) {
  db.prepare('UPDATE users SET name = ?, telegram_chat_id = ?, updated_at = ? WHERE id = ?')
    .run(name, telegramChatId, now, userId);
  return getUserById(db, userId);
}

function registerLoginFailure(db, userId, maxAttempts = 5, lockSeconds = 15 * 60, now = nowSeconds()) {
  const user = getUserById(db, userId);
  if (!user) return;
  const attempts = (user.failed_attempts || 0) + 1;
  const lockedUntil = attempts >= maxAttempts ? now + lockSeconds : 0;
  db.prepare('UPDATE users SET failed_attempts = ?, locked_until = ?, updated_at = ? WHERE id = ?')
    .run(attempts, lockedUntil, now, userId);
}

function resetLoginFailures(db, userId, now = nowSeconds()) {
  db.prepare('UPDATE users SET failed_attempts = 0, locked_until = 0, updated_at = ? WHERE id = ?').run(now, userId);
}

function createSession(db, { userId, tokenHash, csrfToken, expiresAt, ip, userAgent }, now = nowSeconds()) {
  db.prepare(
    'INSERT INTO sessions (user_id, token_hash, csrf_token, created_at, expires_at, ip, user_agent) VALUES (?, ?, ?, ?, ?, ?, ?)'
  ).run(userId, tokenHash, csrfToken, now, expiresAt, ip || '', userAgent || '');
}

function getSessionByTokenHash(db, tokenHash, now = nowSeconds()) {
  return db.prepare(
    `SELECT s.*, u.email, u.name, u.role, u.telegram_chat_id, u.created_at AS user_created_at
       FROM sessions s JOIN users u ON u.id = s.user_id
      WHERE s.token_hash = ? AND s.expires_at > ?`
  ).get(tokenHash, now) || null;
}

function deleteSessionByTokenHash(db, tokenHash) {
  db.prepare('DELETE FROM sessions WHERE token_hash = ?').run(tokenHash);
}

function deleteExpiredSessions(db, now = nowSeconds()) {
  db.prepare('DELETE FROM sessions WHERE expires_at <= ?').run(now);
}

function getSubscription(db, userId, now = nowSeconds()) {
  let sub = db.prepare('SELECT * FROM subscriptions WHERE user_id = ?').get(userId);
  if (!sub) return null;
  if (sub.status === 'active' && sub.expires_at && sub.expires_at <= now) {
    db.prepare("UPDATE subscriptions SET status = 'expired', updated_at = ? WHERE id = ?").run(now, sub.id);
    sub = db.prepare('SELECT * FROM subscriptions WHERE id = ?').get(sub.id);
  } else if (sub.status === 'active' && (!sub.expires_at || sub.expires_at > now)) {
    // active
  } else if (sub.status === 'inactive' && sub.expires_at && sub.expires_at > now) {
    // Defensive: a future expiry should always be active.
    db.prepare("UPDATE subscriptions SET status = 'active', updated_at = ? WHERE id = ?").run(now, sub.id);
    sub = db.prepare('SELECT * FROM subscriptions WHERE id = ?').get(sub.id);
  }
  return sub;
}

function getSubscriptionByToken(db, token, now = nowSeconds()) {
  const sub = db.prepare('SELECT * FROM subscriptions WHERE token = ?').get(token);
  if (!sub) return null;
  return getSubscription(db, sub.user_id, now);
}

function regenerateSubscriptionToken(db, userId, now = nowSeconds()) {
  const token = require('./security').randomToken(32);
  const info = db.prepare('UPDATE subscriptions SET token = ?, updated_at = ? WHERE user_id = ?').run(token, now, userId);
  if (!info.changes) {
    db.prepare(
      'INSERT INTO subscriptions (user_id, token, plan_id, status, created_at, updated_at) VALUES (?, ?, ?, ?, ?, ?)'
    ).run(userId, token, 'premium', 'inactive', now, now);
  }
  return getSubscription(db, userId, now);
}

function createPaymentRecord(db, payment, now = nowSeconds()) {
  db.prepare(
    `INSERT INTO payments
      (id, user_id, provider, provider_payment_id, amount_kopecks, currency, status, plan_id, confirmation_url,
       idempotence_key, created_at, updated_at, description, metadata)
     VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`
  ).run(
    payment.id, payment.userId, payment.provider || 'yookassa', payment.providerPaymentId || null,
    payment.amountKopecks, payment.currency || 'RUB', payment.status || 'creating', payment.planId || 'premium',
    payment.confirmationUrl || '', payment.idempotenceKey, now, now, payment.description || '',
    JSON.stringify(payment.metadata || {})
  );
}

function updatePaymentProviderState(db, id, { providerPaymentId, status, confirmationUrl, paidAt }, now = nowSeconds()) {
  db.prepare(
    `UPDATE payments SET provider_payment_id = COALESCE(?, provider_payment_id), status = ?, confirmation_url = ?,
       paid_at = COALESCE(?, paid_at), updated_at = ? WHERE id = ?`
  ).run(providerPaymentId || null, status, confirmationUrl || '', paidAt || null, now, id);
}

function getPaymentForUser(db, id, userId) {
  return db.prepare('SELECT * FROM payments WHERE id = ? AND user_id = ?').get(id, userId) || null;
}

function getPaymentById(db, id) {
  return db.prepare('SELECT * FROM payments WHERE id = ?').get(id) || null;
}

function getPaymentByProviderId(db, providerPaymentId) {
  return db.prepare('SELECT * FROM payments WHERE provider_payment_id = ?').get(providerPaymentId) || null;
}

function listPaymentsForUser(db, userId, limit = 100) {
  return db.prepare('SELECT * FROM payments WHERE user_id = ? ORDER BY created_at DESC LIMIT ?').all(userId, limit);
}

function publicPayment(row) {
  if (!row) return null;
  return {
    id: row.id,
    status: row.status,
    amount: row.amount_kopecks / 100,
    amountKopecks: row.amount_kopecks,
    currency: row.currency,
    planId: row.plan_id,
    description: row.description,
    confirmationUrl: row.status === 'pending' ? row.confirmation_url : '',
    createdAt: row.created_at,
    updatedAt: row.updated_at,
    paidAt: row.paid_at
  };
}

function publicSubscription(row, tokenUrl) {
  if (!row) return null;
  return {
    planId: row.plan_id,
    status: row.status === 'active' ? 'active' : (row.status === 'expired' ? 'expired' : 'inactive'),
    active: row.status === 'active',
    startedAt: row.started_at,
    expiresAt: row.expires_at,
    updatedAt: row.updated_at,
    token: row.token,
    url: tokenUrl ? `${tokenUrl}/s/${row.token}` : ''
  };
}

/**
 * Atomically marks a payment as succeeded and extends the subscription once.
 * Repeated notifications or polling return duplicate=true without a second extension.
 */
function applyPaymentSuccess(db, providerPaymentId, { days, now = nowSeconds() }) {
  db.exec('BEGIN IMMEDIATE');
  try {
    const payment = db.prepare('SELECT * FROM payments WHERE provider_payment_id = ?').get(providerPaymentId);
    if (!payment) {
      db.exec('ROLLBACK');
      return { applied: false, reason: 'unknown_payment' };
    }
    if (payment.status === 'succeeded') {
      const existing = db.prepare('SELECT * FROM subscriptions WHERE user_id = ?').get(payment.user_id);
      db.exec('COMMIT');
      return { applied: true, duplicate: true, payment, subscription: existing };
    }
    db.prepare("UPDATE payments SET status = 'succeeded', paid_at = COALESCE(paid_at, ?), updated_at = ? WHERE id = ?")
      .run(now, now, payment.id);
    let sub = db.prepare('SELECT * FROM subscriptions WHERE user_id = ?').get(payment.user_id);
    if (!sub) {
      const token = require('./security').randomToken(32);
      db.prepare(
        'INSERT INTO subscriptions (user_id, token, plan_id, status, created_at, updated_at) VALUES (?, ?, ?, ?, ?, ?)'
      ).run(payment.user_id, token, payment.plan_id, 'inactive', now, now);
      sub = db.prepare('SELECT * FROM subscriptions WHERE user_id = ?').get(payment.user_id);
    }
    const activeNow = sub.status === 'active' && sub.expires_at && sub.expires_at > now;
    const base = activeNow ? sub.expires_at : now;
    const expiresAt = base + days * 24 * 60 * 60;
    const startedAt = sub.started_at || now;
    db.prepare(
      "UPDATE subscriptions SET status = 'active', started_at = ?, expires_at = ?, last_payment_id = ?, updated_at = ? WHERE id = ?"
    ).run(startedAt, expiresAt, payment.id, now, sub.id);
    const updatedPayment = db.prepare('SELECT * FROM payments WHERE id = ?').get(payment.id);
    const updatedSub = db.prepare('SELECT * FROM subscriptions WHERE id = ?').get(sub.id);
    db.exec('COMMIT');
    return { applied: true, duplicate: false, payment: updatedPayment, subscription: updatedSub };
  } catch (error) {
    try { db.exec('ROLLBACK'); } catch { /* ignore */ }
    throw error;
  }
}

function applyPaymentNonSuccess(db, providerPaymentId, status, now = nowSeconds()) {
  if (!['canceled', 'failed', 'pending', 'waiting_for_capture'].includes(status)) return { applied: false };
  const payment = db.prepare('SELECT * FROM payments WHERE provider_payment_id = ?').get(providerPaymentId);
  if (!payment) return { applied: false, reason: 'unknown_payment' };
  if (payment.status === 'succeeded') return { applied: true, duplicate: true, payment };
  db.prepare('UPDATE payments SET status = ?, updated_at = ? WHERE id = ?').run(status, now, payment.id);
  return { applied: true, duplicate: false, payment: db.prepare('SELECT * FROM payments WHERE id = ?').get(payment.id) };
}

function recordWebhookEvent(db, { provider, eventType, providerPaymentId, payloadHash }, now = nowSeconds()) {
  try {
    db.prepare(
      'INSERT INTO webhook_events (provider, event_type, provider_payment_id, payload_hash, received_at) VALUES (?, ?, ?, ?, ?)'
    ).run(provider, eventType, providerPaymentId, payloadHash, now);
    return true;
  } catch (error) {
    if (String(error.message || '').includes('UNIQUE')) return false;
    throw error;
  }
}

function createSupportTicket(db, ticket, now = nowSeconds()) {
  const info = db.prepare(
    'INSERT INTO support_tickets (user_id, name, email, subject, message, created_at) VALUES (?, ?, ?, ?, ?, ?)'
  ).run(ticket.userId || null, ticket.name, ticket.email, ticket.subject, ticket.message, now);
  return Number(info.lastInsertRowid);
}

function enqueueNotification(db, { kind, chatId, text, channel = 'telegram' }, now = nowSeconds()) {
  if (!chatId) return null;
  const info = db.prepare(
    'INSERT INTO notifications (channel, kind, chat_id, text, status, created_at) VALUES (?, ?, ?, ?, ?, ?)'
  ).run(channel, kind, String(chatId), text, 'pending', now);
  return Number(info.lastInsertRowid);
}

function pendingNotifications(db, limit = 20) {
  return db.prepare("SELECT * FROM notifications WHERE status = 'pending' ORDER BY created_at ASC, id ASC LIMIT ?").all(limit);
}

function markNotification(db, id, { status, error = '' }, now = nowSeconds()) {
  db.prepare(
    'UPDATE notifications SET status = ?, attempts = attempts + 1, last_error = ?, sent_at = ? WHERE id = ?'
  ).run(status, String(error).slice(0, 500), status === 'sent' ? now : null, id);
}

module.exports = {
  openDatabase,
  nowSeconds,
  publicUser,
  publicPayment,
  publicSubscription,
  createUser,
  getUserById,
  getUserByEmail,
  updateUserProfile,
  registerLoginFailure,
  resetLoginFailures,
  createSession,
  getSessionByTokenHash,
  deleteSessionByTokenHash,
  deleteExpiredSessions,
  getSubscription,
  getSubscriptionByToken,
  regenerateSubscriptionToken,
  createPaymentRecord,
  updatePaymentProviderState,
  getPaymentForUser,
  getPaymentById,
  getPaymentByProviderId,
  listPaymentsForUser,
  applyPaymentSuccess,
  applyPaymentNonSuccess,
  recordWebhookEvent,
  createSupportTicket,
  enqueueNotification,
  pendingNotifications,
  markNotification
};
