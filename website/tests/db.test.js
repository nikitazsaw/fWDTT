'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const dbModule = require('../src/db');

function setupUser(db, email = 'user@example.com') {
  return dbModule.createUser(db, {
    email,
    passwordHash: 'scrypt$dummy',
    name: 'Тест',
    role: 'user'
  }, 1700000000);
}

function addPayment(db, user, providerPaymentId, id = `pay-${providerPaymentId}`, createdAt = 1700000000) {
  dbModule.createPaymentRecord(db, {
    id,
    userId: user.id,
    provider: 'yookassa',
    providerPaymentId,
    amountKopecks: 25000,
    currency: 'RUB',
    status: 'pending',
    planId: 'premium',
    idempotenceKey: `idem-${providerPaymentId}`,
    description: 'FWDTT Premium — 1 месяц',
    metadata: { internal_payment_id: id, user_id: String(user.id), plan_id: 'premium' }
  }, createdAt);
  return dbModule.getPaymentById(db, id);
}

test('user creation creates an inactive subscription and hides password hash', () => {
  const db = dbModule.openDatabase(':memory:');
  const user = setupUser(db);
  const subscription = dbModule.getSubscription(db, user.id, 1700000000);
  assert.equal(subscription.status, 'inactive');
  assert.equal(subscription.expires_at, null);
  assert.ok(subscription.token.length >= 40);

  const pub = dbModule.publicUser(user);
  assert.deepEqual(Object.keys(pub).sort(), ['createdAt', 'email', 'id', 'name', 'role', 'telegramChatId']);
  assert.equal(pub.password_hash, undefined);

  const updated = dbModule.updateUserProfile(db, user.id, { name: 'Новое имя', telegramChatId: '123456789' }, 1700000100);
  assert.equal(updated.name, 'Новое имя');
  assert.equal(updated.telegram_chat_id, '123456789');
  assert.equal(dbModule.getUserByEmail(db, 'user@example.com').id, user.id);
  db.close();
});

test('applyPaymentSuccess activates, extends and is idempotent', () => {
  const db = dbModule.openDatabase(':memory:');
  const user = setupUser(db);
  const now = 1700000000;
  const DAY = 86400;
  addPayment(db, user, 'prov-1', 'pay-1', now);
  const first = dbModule.applyPaymentSuccess(db, 'prov-1', { days: 30, now });
  assert.equal(first.applied, true);
  assert.equal(first.duplicate, false);
  assert.equal(first.payment.status, 'succeeded');
  assert.equal(first.subscription.status, 'active');
  assert.equal(first.subscription.started_at, now);
  assert.equal(first.subscription.expires_at, now + 30 * DAY);
  assert.equal(first.subscription.last_payment_id, 'pay-1');

  const duplicate = dbModule.applyPaymentSuccess(db, 'prov-1', { days: 30, now: now + 3600 });
  assert.equal(duplicate.applied, true);
  assert.equal(duplicate.duplicate, true);
  assert.equal(duplicate.subscription.expires_at, now + 30 * DAY);

  addPayment(db, user, 'prov-2', 'pay-2', now + 3600);
  const second = dbModule.applyPaymentSuccess(db, 'prov-2', { days: 30, now: now + 3600 });
  assert.equal(second.duplicate, false);
  assert.equal(second.subscription.expires_at, now + 60 * DAY);
  assert.equal(second.subscription.started_at, now);

  const unknown = dbModule.applyPaymentSuccess(db, 'missing', { days: 30, now });
  assert.deepEqual(unknown, { applied: false, reason: 'unknown_payment' });
  db.close();
});

test('expired subscription renewal starts from now and keeps started_at', () => {
  const db = dbModule.openDatabase(':memory:');
  const user = setupUser(db);
  const now = 1700000000;
  const DAY = 86400;
  addPayment(db, user, 'prov-a', 'pay-a', now);
  const first = dbModule.applyPaymentSuccess(db, 'prov-a', { days: 30, now });
  const later = now + 40 * DAY;
  const pubBefore = dbModule.publicSubscription(dbModule.getSubscription(db, user.id, later), 'https://fwdtt.example');
  assert.equal(pubBefore.status, 'expired');
  assert.equal(pubBefore.active, false);

  addPayment(db, user, 'prov-b', 'pay-b', later);
  const renewed = dbModule.applyPaymentSuccess(db, 'prov-b', { days: 30, now: later });
  assert.equal(renewed.subscription.status, 'active');
  assert.equal(renewed.subscription.expires_at, later + 30 * DAY);
  assert.equal(renewed.subscription.started_at, first.subscription.started_at);
  db.close();
});

test('non-success payment statuses never downgrade succeeded payments', () => {
  const db = dbModule.openDatabase(':memory:');
  const user = setupUser(db);
  addPayment(db, user, 'prov-1', 'pay-1');

  const canceled = dbModule.applyPaymentNonSuccess(db, 'prov-1', 'canceled', 1700000100);
  assert.equal(canceled.applied, true);
  assert.equal(canceled.payment.status, 'canceled');
  const upgraded = dbModule.applyPaymentNonSuccess(db, 'prov-1', 'bogus', 1700000150);
  assert.deepEqual(upgraded, { applied: false });
  assert.equal(dbModule.applyPaymentNonSuccess(db, 'nope', 'canceled').applied, false);

  addPayment(db, user, 'prov-2', 'pay-2');
  dbModule.applyPaymentSuccess(db, 'prov-2', { days: 30, now: 1700000200 });
  const after = dbModule.applyPaymentNonSuccess(db, 'prov-2', 'canceled', 1700000300);
  assert.equal(after.applied, true);
  assert.equal(after.duplicate, true);
  assert.equal(dbModule.getPaymentById(db, 'pay-2').status, 'succeeded');
  db.close();
});

test('subscription tokens can be regenerated and expire', () => {
  const db = dbModule.openDatabase(':memory:');
  const user = setupUser(db);
  const initial = dbModule.getSubscription(db, user.id, 1700000000);
  const newSub = dbModule.regenerateSubscriptionToken(db, user.id, 1700000100);
  assert.notEqual(newSub.token, initial.token);
  assert.equal(dbModule.getSubscriptionByToken(db, initial.token, 1700000100), null);
  assert.equal(dbModule.getSubscriptionByToken(db, newSub.token, 1700000100).user_id, user.id);

  db.prepare("UPDATE subscriptions SET status = 'active', started_at = ?, expires_at = ? WHERE user_id = ?")
    .run(1700000000, 1700000500, user.id);
  const active = dbModule.getSubscriptionByToken(db, newSub.token, 1700000400);
  assert.equal(active.status, 'active');
  const expired = dbModule.getSubscriptionByToken(db, newSub.token, 1700000600);
  assert.equal(expired.status, 'expired');
  db.close();
});

test('publicPayment exposes confirmation URL only while pending', () => {
  const db = dbModule.openDatabase(':memory:');
  const user = setupUser(db);
  addPayment(db, user, 'prov-1', 'pay-1');
  dbModule.updatePaymentProviderState(db, 'pay-1', {
    providerPaymentId: 'prov-1',
    status: 'pending',
    confirmationUrl: 'https://yoomoney.ru/checkout/test'
  }, 1700000010);
  const pending = dbModule.publicPayment(dbModule.getPaymentById(db, 'pay-1'));
  assert.equal(pending.confirmationUrl, 'https://yoomoney.ru/checkout/test');
  assert.equal(pending.amount, 250);
  assert.equal(pending.amountKopecks, 25000);
  assert.equal(pending.planId, 'premium');

  dbModule.applyPaymentSuccess(db, 'prov-1', { days: 30, now: 1700000020 });
  const succeeded = dbModule.publicPayment(dbModule.getPaymentById(db, 'pay-1'));
  assert.equal(succeeded.status, 'succeeded');
  assert.equal(succeeded.confirmationUrl, '');
  assert.equal(succeeded.paidAt, 1700000020);
  assert.equal(dbModule.getPaymentForUser(db, 'pay-1', user.id + 1), null);
  assert.equal(dbModule.listPaymentsForUser(db, user.id).length, 1);
  db.close();
});

test('webhook events are deduplicated and notifications are queued', () => {
  const db = dbModule.openDatabase(':memory:');
  const event = { provider: 'yookassa', eventType: 'payment.succeeded', providerPaymentId: 'prov-1', payloadHash: 'hash-1' };
  assert.equal(dbModule.recordWebhookEvent(db, event, 1700000000), true);
  assert.equal(dbModule.recordWebhookEvent(db, event, 1700000100), false);
  assert.equal(dbModule.recordWebhookEvent(db, { ...event, payloadHash: 'hash-2' }, 1700000200), true);

  const ticketId = dbModule.createSupportTicket(db, {
    userId: null, name: 'Иван', email: 'ivan@example.com', subject: 'Тема', message: 'Текст сообщения'
  }, 1700000000);
  assert.ok(ticketId > 0);
  const ticket = db.prepare('SELECT * FROM support_tickets WHERE id = ?').get(ticketId);
  assert.equal(ticket.status, 'new');
  assert.equal(ticket.subject, 'Тема');

  assert.equal(dbModule.enqueueNotification(db, { kind: 'support', chatId: '', text: 'x' }), null);
  const id = dbModule.enqueueNotification(db, { kind: 'support', chatId: '100', text: 'hello' }, 1700000000);
  assert.ok(id > 0);
  const pending = dbModule.pendingNotifications(db);
  assert.equal(pending.length, 1);
  assert.equal(pending[0].chat_id, '100');
  dbModule.markNotification(db, id, { status: 'pending', error: 'temporary' }, 1700000010);
  const retried = dbModule.pendingNotifications(db)[0];
  assert.equal(retried.attempts, 1);
  assert.equal(retried.last_error, 'temporary');
  dbModule.markNotification(db, id, { status: 'sent' }, 1700000020);
  assert.equal(dbModule.pendingNotifications(db).length, 0);
  const sent = db.prepare('SELECT * FROM notifications WHERE id = ?').get(id);
  assert.equal(sent.status, 'sent');
  assert.equal(sent.sent_at, 1700000020);
  db.close();
});
