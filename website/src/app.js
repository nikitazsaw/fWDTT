'use strict';

const http = require('node:http');
const fs = require('node:fs');
const path = require('node:path');

const { buildConfig, loadSubscriptionLinks } = require('./config');
const dbModule = require('./db');
const security = require('./security');
const yookassa = require('./yookassa');
const telegram = require('./telegram');
const { createDownloadService, DownloadInfoError } = require('./download');

const COOKIE_NAME = 'fwdtt_session';
const MIME = {
  '.html': 'text/html; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.mjs': 'text/javascript; charset=utf-8',
  '.json': 'application/json; charset=utf-8',
  '.svg': 'image/svg+xml; charset=utf-8',
  '.png': 'image/png',
  '.jpg': 'image/jpeg',
  '.jpeg': 'image/jpeg',
  '.webp': 'image/webp',
  '.ico': 'image/x-icon',
  '.ttf': 'font/ttf; charset=utf-8',
  '.otf': 'font/otf; charset=utf-8',
  '.woff2': 'font/woff2',
  '.woff': 'font/woff',
  '.txt': 'text/plain; charset=utf-8',
  '.webmanifest': 'application/manifest+json'
};

const CLEAN_ROUTES = {
  '/': '/index.html',
  '/download': '/download.html',
  '/subscription': '/subscription.html',
  '/configs': '/configs.html',
  '/faq': '/faq.html',
  '/support': '/support.html',
  '/login': '/login.html',
  '/account': '/account.html'
};

class HttpError extends Error {
  constructor(status, code, message, extra = {}) {
    super(message);
    this.name = 'HttpError';
    this.status = status;
    this.code = code;
    this.extra = extra;
  }
}

class RateLimiter {
  constructor(limit, windowMs) {
    this.limit = limit;
    this.windowMs = windowMs;
    this.hits = new Map();
  }
  allow(key) {
    const now = Date.now();
    const entry = this.hits.get(key);
    if (!entry || entry.resetAt <= now) {
      if (this.hits.size > 5000) this.hits.clear();
      this.hits.set(key, { count: 1, resetAt: now + this.windowMs });
      return true;
    }
    entry.count++;
    return entry.count <= this.limit;
  }
}

function securityHeaders(extra = {}) {
  return {
    'X-Content-Type-Options': 'nosniff',
    'X-Frame-Options': 'DENY',
    'Referrer-Policy': 'strict-origin-when-cross-origin',
    'Permissions-Policy': 'camera=(), microphone=(), geolocation=(), payment=()',
    'Cross-Origin-Opener-Policy': 'same-origin',
    'Content-Security-Policy': "default-src 'self'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'; object-src 'none'; img-src 'self' data:; style-src 'self'; font-src 'self'; script-src 'self'; connect-src 'self'",
    ...extra
  };
}

function send(res, status, body, headers = {}) {
  const buffer = Buffer.isBuffer(body) ? body : Buffer.from(String(body ?? ''), 'utf8');
  res.writeHead(status, {
    ...securityHeaders(),
    'Content-Length': buffer.length,
    ...headers
  });
  if (res.req && res.req.method === 'HEAD') res.end();
  else res.end(buffer);
}

function sendJson(res, status, payload, headers = {}) {
  const body = JSON.stringify(payload);
  send(res, status, body, {
    'Content-Type': 'application/json; charset=utf-8',
    'Cache-Control': 'no-store',
    ...headers
  });
}

function readRawBody(req, maxBytes) {
  return new Promise((resolve, reject) => {
    const chunks = [];
    let total = 0;
    let done = false;
    req.on('data', (chunk) => {
      if (done) return;
      total += chunk.length;
      if (total > maxBytes) {
        done = true;
        reject(new HttpError(413, 'payload_too_large', 'Слишком большой запрос.'));
        req.resume();
        return;
      }
      chunks.push(chunk);
    });
    req.on('end', () => { if (!done) resolve(Buffer.concat(chunks)); });
    req.on('error', (error) => { if (!done) { done = true; reject(error); } });
  });
}

async function readJson(req, maxBytes = 64 * 1024) {
  const raw = await readRawBody(req, maxBytes);
  if (raw.length === 0) return {};
  try {
    const value = JSON.parse(raw.toString('utf8'));
    if (!value || typeof value !== 'object' || Array.isArray(value)) {
      throw new Error('not an object');
    }
    return value;
  } catch {
    throw new HttpError(400, 'invalid_json', 'Некорректный формат запроса.');
  }
}

function clientIp(req, config) {
  if (config.trustProxy) {
    const forwarded = req.headers['x-forwarded-for'];
    if (typeof forwarded === 'string' && forwarded.length > 0) return forwarded.split(',')[0].trim();
  }
  return req.socket.remoteAddress || 'unknown';
}

function sessionCookie(config, token) {
  const maxAge = Math.max(1, Math.round(config.sessionTtlDays * 86400));
  const parts = [
    `${COOKIE_NAME}=${encodeURIComponent(token)}`,
    'Path=/',
    'HttpOnly',
    'SameSite=Lax',
    `Max-Age=${maxAge}`
  ];
  if (config.secureCookie) parts.push('Secure');
  return parts.join('; ');
}

function clearCookie(config) {
  const parts = [`${COOKIE_NAME}=`, 'Path=/', 'HttpOnly', 'SameSite=Lax', 'Max-Age=0'];
  if (config.secureCookie) parts.push('Secure');
  return parts.join('; ');
}

function sameOrigin(req, config) {
  const origin = req.headers.origin;
  if (!origin) return true;
  try {
    const candidate = new URL(origin);
    const base = new URL(config.baseUrl);
    if (candidate.host === base.host) return true;
    return Boolean(req.headers.host) && candidate.host === req.headers.host;
  } catch {
    return false;
  }
}

function publicUserFromRow(row) {
  return {
    id: row.user_id,
    email: row.email,
    name: row.name,
    role: row.role,
    telegramChatId: row.telegram_chat_id,
    createdAt: row.user_created_at || row.created_at
  };
}

function subscriptionPayload(config, db, sub, token) {
  const links = loadSubscriptionLinks(config).map((item) => ({
    name: item.name,
    link: substituteLink(item.link, { config, db, sub, token })
  }));
  return {
    v: 1,
    name: config.premium.name,
    plan: sub.plan_id,
    status: 'active',
    expiresAt: new Date(sub.expires_at * 1000).toISOString(),
    expiresAtUnix: sub.expires_at,
    updatedAt: new Date(sub.updated_at * 1000).toISOString(),
    links,
    ...(links.length === 0 ? { notice: 'configuration_pending' } : {})
  };
}

function substituteLink(template, { config, db, sub, token }) {
  const user = dbModule.getUserById(db, sub.user_id);
  const subscriptionUrl = `${config.baseUrl}/s/${token}`;
  return String(template)
    .replaceAll('{token}', encodeURIComponent(token))
    .replaceAll('{email}', encodeURIComponent(user ? user.email : ''))
    .replaceAll('{userId}', String(sub.user_id))
    .replaceAll('{baseUrl}', config.baseUrl)
    .replaceAll('{subscriptionUrl}', subscriptionUrl);
}

function verifyProviderPayment(localPayment, provider) {
  if (!provider.id || provider.id !== localPayment.provider_payment_id) return 'payment_id_mismatch';
  if (provider.amountKopecks === null || provider.amountKopecks !== localPayment.amount_kopecks) return 'amount_mismatch';
  if (String(provider.currency).toUpperCase() !== localPayment.currency.toUpperCase()) return 'currency_mismatch';
  if (String(provider.metadata.internal_payment_id || '') !== localPayment.id) return 'metadata_payment_mismatch';
  if (String(provider.metadata.user_id || '') !== String(localPayment.user_id)) return 'metadata_user_mismatch';
  if (String(provider.metadata.plan_id || '') !== localPayment.plan_id) return 'metadata_plan_mismatch';
  return '';
}

function createApp(overrides = {}, deps = {}) {
  const config = buildConfig(overrides);
  const db = deps.db || dbModule.openDatabase(config.dbPath);
  const fetchImpl = deps.fetchImpl || fetch;
  const logger = deps.logger || console;
  const download = createDownloadService(config, { fetchImpl });
  const limiters = {
    login: new RateLimiter(40, 10 * 60 * 1000),
    register: new RateLimiter(30, 60 * 60 * 1000),
    support: new RateLimiter(15, 10 * 60 * 1000),
    payment: new RateLimiter(30, 10 * 60 * 1000)
  };

  function authFromRequest(req) {
    const cookies = security.parseCookies(req.headers.cookie);
    const token = cookies[COOKIE_NAME];
    if (!token || token.length > 512) return null;
    const tokenHash = security.sha256(token);
    const session = dbModule.getSessionByTokenHash(db, tokenHash, dbModule.nowSeconds());
    if (!session) return null;
    return { session, tokenHash, cookieToken: token };
  }

  function requireAuth(req, { csrf = false } = {}) {
    const auth = authFromRequest(req);
    if (!auth) throw new HttpError(401, 'unauthorized', 'Требуется вход в аккаунт.');
    if (csrf) {
      const provided = req.headers['x-csrf-token'];
      if (typeof provided !== 'string' || !security.safeEqual(provided, auth.session.csrf_token)) {
        throw new HttpError(403, 'csrf_invalid', 'Сессия устарела. Обновите страницу и повторите действие.');
      }
    }
    return auth;
  }

  function subscriptionForUser(userId) {
    const now = dbModule.nowSeconds();
    const sub = dbModule.getSubscription(db, userId, now);
    if (!sub) return null;
    const result = dbModule.publicSubscription(sub, config.baseUrl);
    result.linksReady = loadSubscriptionLinks(config).length > 0;
    return result;
  }

  function mePayload(auth) {
    const user = publicUserFromRow(auth.session);
    const now = dbModule.nowSeconds();
    const payments = dbModule.listPaymentsForUser(db, auth.session.user_id, 100).map(dbModule.publicPayment);
    return {
      user,
      subscription: subscriptionForUser(auth.session.user_id),
      payments,
      csrfToken: auth.session.csrf_token,
      plan: config.premium,
      paymentsEnabled: yookassa.isConfigured(config),
      serverTime: now
    };
  }

  function publicConfig() {
    return {
      plan: config.premium,
      paymentsEnabled: yookassa.isConfigured(config),
      subscriptionLinksConfigured: loadSubscriptionLinks(config).length > 0,
      repository: config.github.repo,
      repoUrl: download.repoUrl(),
      releasesUrl: `${download.repoUrl()}/releases`,
      supportTelegramUrl: config.supportTelegramUrl
    };
  }

  function triggerOutbox() {
    if (!telegram.isConfigured(config)) return;
    setImmediate(() => {
      telegram.processOutbox(db, config, { fetchImpl }).catch((error) => logger.error('[telegram]', error.message));
    });
  }

  function enqueueTelegram(kind, text, userChatId = '') {
    return telegram.enqueueTelegram(db, {
      kind,
      text,
      adminChatId: config.telegram.adminChatId,
      userChatId
    });
  }

  async function createSessionFor(user, req) {
    const token = security.randomToken(32);
    const csrfToken = security.randomToken(24);
    const now = dbModule.nowSeconds();
    const expiresAt = now + Math.round(config.sessionTtlDays * 86400);
    dbModule.createSession(db, {
      userId: user.id,
      tokenHash: security.sha256(token),
      csrfToken,
      expiresAt,
      ip: clientIp(req, config),
      userAgent: security.sanitizeText(req.headers['user-agent'] || '', 300)
    }, now);
    return { token, csrfToken };
  }

  async function handleRegister(req, res) {
    const ip = clientIp(req, config);
    if (!limiters.register.allow(ip)) throw new HttpError(429, 'rate_limited', 'Слишком много попыток регистрации. Попробуйте позже.');
    const body = await readJson(req, 16 * 1024);
    const name = security.sanitizeText(body.name, 80);
    const email = security.normalizeEmail(body.email);
    const password = typeof body.password === 'string' ? body.password : '';
    if (name.length < 2) throw new HttpError(400, 'invalid_name', 'Укажите имя (не менее 2 символов).');
    if (!security.validEmail(email)) throw new HttpError(400, 'invalid_email', 'Укажите корректный email.');
    const passwordError = security.validatePassword(password);
    if (passwordError) throw new HttpError(400, 'weak_password', passwordError);
    if (dbModule.getUserByEmail(db, email)) throw new HttpError(409, 'email_taken', 'Аккаунт с таким email уже существует.');
    const passwordHash = await security.hashPassword(password);
    let user;
    try {
      user = dbModule.createUser(db, { email, passwordHash, name, role: config.adminEmails.includes(email) ? 'admin' : 'user' });
    } catch (error) {
      if (String(error.message || '').includes('UNIQUE')) {
        throw new HttpError(409, 'email_taken', 'Аккаунт с таким email уже существует.');
      }
      throw error;
    }
    const { token, csrfToken } = await createSessionFor(user, req);
    enqueueTelegram('registration', `FWDTT: новый пользователь\n${name} · ${email}`, '');
    triggerOutbox();
    sendJson(res, 201, {
      user: dbModule.publicUser(user),
      csrfToken,
      subscription: subscriptionForUser(user.id),
      plan: config.premium
    }, { 'Set-Cookie': sessionCookie(config, token) });
  }

  async function handleLogin(req, res) {
    const ip = clientIp(req, config);
    if (!limiters.login.allow(ip)) throw new HttpError(429, 'rate_limited', 'Слишком много попыток входа. Попробуйте позже.');
    const body = await readJson(req, 16 * 1024);
    const email = security.normalizeEmail(body.email);
    const password = typeof body.password === 'string' ? body.password : '';
    if (!email || !password) throw new HttpError(400, 'invalid_credentials', 'Введите email и пароль.');
    const user = dbModule.getUserByEmail(db, email);
    const now = dbModule.nowSeconds();
    if (user && user.locked_until > now) {
      throw new HttpError(429, 'account_locked', 'Слишком много неудачных попыток. Повторите вход позже.');
    }
    const ok = user ? await security.verifyPassword(password, user.password_hash) : false;
    if (!ok) {
      if (user) dbModule.registerLoginFailure(db, user.id, 5, 15 * 60, now);
      throw new HttpError(401, 'invalid_credentials', 'Неверный email или пароль.');
    }
    dbModule.resetLoginFailures(db, user.id, now);
    const { token, csrfToken } = await createSessionFor(user, req);
    const auth = { session: { ...user, csrf_token: csrfToken, user_id: user.id, user_created_at: user.created_at } };
    sendJson(res, 200, {
      user: dbModule.publicUser(user),
      csrfToken,
      subscription: subscriptionForUser(user.id),
      plan: config.premium
    }, { 'Set-Cookie': sessionCookie(config, token) });
  }

  async function handleLogout(req, res) {
    const auth = requireAuth(req, { csrf: true });
    dbModule.deleteSessionByTokenHash(db, auth.tokenHash);
    sendJson(res, 200, { ok: true }, { 'Set-Cookie': clearCookie(config) });
  }

  async function handleUpdateMe(req, res) {
    const auth = requireAuth(req, { csrf: true });
    const body = await readJson(req, 16 * 1024);
    const current = dbModule.getUserById(db, auth.session.user_id);
    let name = current.name;
    let telegramChatId = current.telegram_chat_id;
    if (body.name !== undefined) {
      name = security.sanitizeText(body.name, 80);
      if (name.length < 2) throw new HttpError(400, 'invalid_name', 'Укажите имя (не менее 2 символов).');
    }
    if (body.telegramChatId !== undefined) {
      telegramChatId = security.sanitizeText(body.telegramChatId, 32);
      if (telegramChatId && !/^-?\d{5,20}$/.test(telegramChatId)) {
        throw new HttpError(400, 'invalid_telegram_chat', 'Telegram chat ID должен состоять из цифр (возможен знак минус).');
      }
    }
    const updated = dbModule.updateUserProfile(db, current.id, { name, telegramChatId });
    dbModule.deleteExpiredSessions(db);
    sendJson(res, 200, { user: dbModule.publicUser(updated), subscription: subscriptionForUser(updated.id) });
  }

  async function handleCreatePayment(req, res) {
    const auth = requireAuth(req, { csrf: true });
    const ip = clientIp(req, config);
    if (!limiters.payment.allow(ip)) throw new HttpError(429, 'rate_limited', 'Слишком много запросов на оплату. Попробуйте позже.');
    if (!yookassa.isConfigured(config)) {
      throw new HttpError(503, 'payments_not_configured', 'Оплата временно недоступна: платёжный провайдер ещё не подключён.');
    }
    const body = await readJson(req, 8 * 1024);
    if (body.planId && body.planId !== config.premium.id) throw new HttpError(400, 'unknown_plan', 'Выбран неизвестный тариф.');
    const user = dbModule.getUserById(db, auth.session.user_id);
    const now = dbModule.nowSeconds();
    const recent = dbModule.listPaymentsForUser(db, user.id, 5)
      .find((p) => ['pending', 'waiting_for_capture'].includes(p.status) && p.confirmation_url && now - p.created_at < 300);
    if (recent) {
      sendJson(res, 200, { payment: dbModule.publicPayment(recent), reused: true });
      return;
    }
    const id = security.randomId();
    const idempotenceKey = security.randomId();
    const record = {
      id, userId: user.id, provider: 'yookassa', providerPaymentId: null,
      amountKopecks: config.premium.priceKopecks, currency: config.premium.currency,
      status: 'creating', planId: config.premium.id, confirmationUrl: '', idempotenceKey,
      description: `${config.premium.name} — 1 месяц`,
      metadata: { internal_payment_id: id, user_id: String(user.id), plan_id: config.premium.id }
    };
    dbModule.createPaymentRecord(db, record, now);
    let provider;
    try {
      provider = await yookassa.createPayment(config, { payment: record, user, idempotenceKey, fetchImpl });
    } catch (error) {
      dbModule.updatePaymentProviderState(db, id, { status: 'failed' }, dbModule.nowSeconds());
      enqueueTelegram('payment_error', `FWDTT: ошибка создания платежа\nПользователь: ${user.email}\nПричина: ${error.message}`, '');
      triggerOutbox();
      if (error instanceof yookassa.PaymentProviderError) {
        throw new HttpError(error.status >= 500 ? 502 : 502, error.code, error.message);
      }
      throw error;
    }
    if (provider.amountKopecks !== record.amountKopecks || provider.currency !== record.currency) {
      dbModule.updatePaymentProviderState(db, id, { providerPaymentId: provider.id, status: 'failed' }, dbModule.nowSeconds());
      throw new HttpError(502, 'provider_amount_mismatch', 'Платёжный провайдер вернул неожиданную сумму. Платёж отменён.');
    }
    const status = ['pending', 'waiting_for_capture', 'succeeded', 'canceled'].includes(provider.status) ? provider.status : 'pending';
    dbModule.updatePaymentProviderState(db, id, {
      providerPaymentId: provider.id, status, confirmationUrl: provider.confirmationUrl
    }, dbModule.nowSeconds());
    if (status === 'succeeded') {
      const result = dbModule.applyPaymentSuccess(db, provider.id, { days: config.premium.days });
      if (result.applied && !result.duplicate) {
        const sub = result.subscription;
        enqueueTelegram('payment', `FWDTT: оплата получена\n${user.name} · ${user.email}\n${config.premium.name}: ${config.premium.priceRub} ₽\nПодписка активна до ${new Date(sub.expires_at * 1000).toISOString()}`, user.telegram_chat_id);
        triggerOutbox();
      }
    }
    const updated = dbModule.getPaymentById(db, id);
    sendJson(res, 201, { payment: dbModule.publicPayment(updated), reused: false });
  }

  async function handleSyncPayment(req, res) {
    const auth = requireAuth(req, { csrf: true });
    const id = security.sanitizeText(req.params.id, 80);
    const payment = dbModule.getPaymentForUser(db, id, auth.session.user_id);
    if (!payment) throw new HttpError(404, 'payment_not_found', 'Платёж не найден.');
    if (payment.status === 'succeeded') {
      sendJson(res, 200, { payment: dbModule.publicPayment(payment), subscription: subscriptionForUser(auth.session.user_id) });
      return;
    }
    if (!payment.provider_payment_id) throw new HttpError(409, 'payment_not_ready', 'Платёж ещё не создан у провайдера.');
    if (!yookassa.isConfigured(config)) throw new HttpError(503, 'payments_not_configured', 'Платёжный провайдер не настроен.');
    let provider;
    try {
      provider = await yookassa.fetchPayment(config, payment.provider_payment_id, { fetchImpl });
    } catch (error) {
      if (error instanceof yookassa.PaymentProviderError) throw new HttpError(502, error.code, error.message);
      throw error;
    }
    const mismatch = verifyProviderPayment(payment, provider);
    if (mismatch) {
      enqueueTelegram('payment_mismatch', `FWDTT: платёж не прошёл проверку\nПлатёж: ${payment.id}\nПричина: ${mismatch}`, '');
      triggerOutbox();
      throw new HttpError(409, 'payment_verification_failed', 'Не удалось подтвердить данные платежа.');
    }
    await applyProviderOutcome(payment, provider);
    const updated = dbModule.getPaymentById(db, payment.id);
    sendJson(res, 200, { payment: dbModule.publicPayment(updated), subscription: subscriptionForUser(auth.session.user_id) });
  }

  async function applyProviderOutcome(localPayment, provider) {
    const now = dbModule.nowSeconds();
    const status = ['pending', 'waiting_for_capture', 'succeeded', 'canceled'].includes(provider.status) ? provider.status : '';
    if (status === 'succeeded') {
      if (provider.amountKopecks !== localPayment.amount_kopecks || provider.currency.toUpperCase() !== localPayment.currency.toUpperCase()) {
        enqueueTelegram('payment_mismatch', `FWDTT: платёж не прошёл проверку суммы\nПлатёж: ${localPayment.id}`, '');
        triggerOutbox();
        return { applied: false, mismatch: 'amount_mismatch' };
      }
      const result = dbModule.applyPaymentSuccess(db, provider.id, { days: config.premium.days, now });
      if (result.applied && !result.duplicate) {
        const user = dbModule.getUserById(db, result.payment.user_id);
        enqueueTelegram('payment', `FWDTT: оплата получена\n${user ? `${user.name} · ${user.email}` : 'пользователь'}\n${config.premium.name}: ${config.premium.priceRub} ₽\nПодписка активна до ${new Date(result.subscription.expires_at * 1000).toISOString()}`, user ? user.telegram_chat_id : '');
        triggerOutbox();
      }
      return result;
    }
    if (status === 'canceled') {
      return dbModule.applyPaymentNonSuccess(db, provider.id, 'canceled', now);
    }
    if (status === 'waiting_for_capture' || status === 'pending') {
      if (localPayment.status !== 'succeeded') dbModule.updatePaymentProviderState(db, localPayment.id, {
        status, confirmationUrl: localPayment.confirmation_url
      }, now);
    }
    return { applied: true, duplicate: true };
  }

  async function handleWebhookYooKassa(req, res) {
    const raw = await readRawBody(req, 256 * 1024);
    let body;
    try { body = JSON.parse(raw.toString('utf8')); } catch {
      throw new HttpError(400, 'invalid_json', 'Некорректный JSON.');
    }
    const eventType = body && typeof body.event === 'string' ? body.event : '';
    const providerPaymentId = body && body.object && typeof body.object.id === 'string' ? body.object.id : '';
    if (!eventType.startsWith('payment.') || !providerPaymentId) {
      throw new HttpError(400, 'invalid_webhook', 'Некорректное уведомление.');
    }
    const payloadHash = security.sha256(raw);
    const local = dbModule.getPaymentByProviderId(db, providerPaymentId);
    if (!local) {
      dbModule.recordWebhookEvent(db, { provider: 'yookassa', eventType, providerPaymentId, payloadHash });
      sendJson(res, 200, { ok: true, ignored: 'unknown_payment' });
      return;
    }
    if (!yookassa.isConfigured(config)) throw new HttpError(503, 'payments_not_configured', 'Платёжный провайдер не настроен.');
    let provider;
    try {
      provider = await yookassa.fetchPayment(config, providerPaymentId, { fetchImpl });
    } catch (error) {
      throw new HttpError(502, 'provider_check_failed', error.message || 'Не удалось проверить платёж у провайдера.');
    }
    const mismatch = verifyProviderPayment(local, provider);
    if (mismatch) {
      enqueueTelegram('payment_mismatch', `FWDTT: подозрительное уведомление о платеже\nПлатёж: ${local.id}\nПричина: ${mismatch}`, '');
      triggerOutbox();
      dbModule.recordWebhookEvent(db, { provider: 'yookassa', eventType, providerPaymentId, payloadHash });
      sendJson(res, 200, { ok: true, ignored: 'verification_failed' });
      return;
    }
    await applyProviderOutcome(local, provider);
    dbModule.recordWebhookEvent(db, { provider: 'yookassa', eventType, providerPaymentId, payloadHash });
    sendJson(res, 200, { ok: true });
  }

  async function handleSupport(req, res) {
    const ip = clientIp(req, config);
    if (!limiters.support.allow(ip)) throw new HttpError(429, 'rate_limited', 'Слишком много обращений. Попробуйте позже.');
    const body = await readJson(req, 32 * 1024);
    const auth = authFromRequest(req);
    const name = security.sanitizeText(body.name, 100);
    const email = security.normalizeEmail(body.email);
    const subject = security.sanitizeText(body.subject, 150);
    const message = security.sanitizeText(body.message, 5000);
    if (name.length < 2) throw new HttpError(400, 'invalid_name', 'Укажите имя.');
    if (!security.validEmail(email)) throw new HttpError(400, 'invalid_email', 'Укажите корректный email для ответа.');
    if (subject.length < 3) throw new HttpError(400, 'invalid_subject', 'Укажите тему обращения.');
    if (message.length < 10) throw new HttpError(400, 'invalid_message', 'Опишите вопрос подробнее (не менее 10 символов).');
    const id = dbModule.createSupportTicket(db, {
      userId: auth ? auth.session.user_id : null, name, email, subject, message
    });
    enqueueTelegram('support', `FWDTT: обращение #${id}\n${name} · ${email}\nТема: ${subject}\n\n${message}`.slice(0, 3900), '');
    triggerOutbox();
    sendJson(res, 201, { ok: true, ticketId: id });
  }

  function handleSubscriptionToken(res, token) {
    if (!/^[A-Za-z0-9_-]{20,128}$/.test(token)) throw new HttpError(404, 'subscription_not_found', 'Подписка не найдена.');
    const sub = dbModule.getSubscriptionByToken(db, token, dbModule.nowSeconds());
    if (!sub) throw new HttpError(404, 'subscription_not_found', 'Подписка не найдена.');
    if (sub.status !== 'active' || !sub.expires_at || sub.expires_at <= dbModule.nowSeconds()) {
      throw new HttpError(402, 'subscription_inactive', 'Подписка не активна. Оформите FWDTT Premium в личном кабинете.');
    }
    sendJson(res, 200, subscriptionPayload(config, db, sub, token), {
      'Cache-Control': 'no-store, max-age=0',
      'Profile-Update-Interval': '1'
    });
  }

  async function handleApi(req, res, url) {
    const method = req.method || 'GET';
    const pathname = url.pathname;
    const mutation = !['GET', 'HEAD', 'OPTIONS'].includes(method);
    if (mutation && !sameOrigin(req, config)) {
      throw new HttpError(403, 'origin_invalid', 'Запрос отклонён: недопустимый источник.');
    }
    if (method === 'OPTIONS') {
      send(res, 204, '', { Allow: 'GET,HEAD,POST,PATCH,OPTIONS' });
      return;
    }

    if (pathname === '/api/health' && method === 'GET') {
      sendJson(res, 200, { ok: true, time: new Date().toISOString() });
      return;
    }
    if (pathname === '/api/config/public' && method === 'GET') {
      sendJson(res, 200, publicConfig());
      return;
    }
    if (pathname === '/api/download' && method === 'GET') {
      try {
        sendJson(res, 200, await download.getDownloadInfo());
      } catch (error) {
        if (error instanceof DownloadInfoError) {
          sendJson(res, 200, download.fallbackInfo(error));
          return;
        }
        throw error;
      }
      return;
    }
    if (pathname === '/api/auth/register' && method === 'POST') { await handleRegister(req, res); return; }
    if (pathname === '/api/auth/login' && method === 'POST') { await handleLogin(req, res); return; }
    if (pathname === '/api/auth/logout' && method === 'POST') { await handleLogout(req, res); return; }
    if (pathname === '/api/me' && method === 'GET') {
      const auth = requireAuth(req);
      sendJson(res, 200, { ...mePayload(auth), subscription: subscriptionForUser(auth.session.user_id) });
      return;
    }
    if (pathname === '/api/me' && method === 'PATCH') { await handleUpdateMe(req, res); return; }
    if (pathname === '/api/subscription/regenerate' && method === 'POST') {
      const auth = requireAuth(req, { csrf: true });
      dbModule.regenerateSubscriptionToken(db, auth.session.user_id, dbModule.nowSeconds());
      sendJson(res, 200, { subscription: subscriptionForUser(auth.session.user_id) });
      return;
    }
    if (pathname === '/api/payments' && method === 'POST') { await handleCreatePayment(req, res); return; }
    let match = pathname.match(/^\/api\/payments\/([A-Za-z0-9_-]{1,80})\/sync$/);
    if (match && method === 'POST') {
      req.params = { id: match[1] };
      await handleSyncPayment(req, res);
      return;
    }
    match = pathname.match(/^\/api\/payments\/([A-Za-z0-9_-]{1,80})$/);
    if (match && method === 'GET') {
      const auth = requireAuth(req);
      const payment = dbModule.getPaymentForUser(db, match[1], auth.session.user_id);
      if (!payment) throw new HttpError(404, 'payment_not_found', 'Платёж не найден.');
      sendJson(res, 200, { payment: dbModule.publicPayment(payment) });
      return;
    }
    if (pathname === '/api/webhooks/yookassa' && method === 'POST') { await handleWebhookYooKassa(req, res); return; }
    if (pathname === '/api/support' && method === 'POST') { await handleSupport(req, res); return; }
    throw new HttpError(404, 'not_found', 'Метод API не найден.');
  }

  function serveStatic(req, res, url) {
    const method = req.method || 'GET';
    if (method !== 'GET' && method !== 'HEAD') throw new HttpError(405, 'method_not_allowed', 'Метод не поддерживается.');
    let pathname;
    try { pathname = decodeURIComponent(url.pathname); } catch { throw new HttpError(400, 'bad_request', 'Некорректный адрес.'); }
    const mapped = CLEAN_ROUTES[pathname] || pathname;
    const relative = mapped.replace(/^\/+/, '');
    const filePath = path.resolve(config.publicDir, relative);
    const root = path.resolve(config.publicDir);
    if (filePath !== root && !filePath.startsWith(root + path.sep)) throw new HttpError(404, 'not_found', 'Страница не найдена.');
    let target = filePath;
    let stat = null;
    try { stat = fs.statSync(target); } catch { stat = null; }
    if (stat && stat.isDirectory()) {
      target = path.join(target, 'index.html');
      try { stat = fs.statSync(target); } catch { stat = null; }
    }
    if (!stat || !stat.isFile()) {
      try {
        const notFound = fs.readFileSync(path.join(root, '404.html'));
        send(res, 404, notFound, { 'Content-Type': 'text/html; charset=utf-8', 'Cache-Control': 'no-store' });
      } catch {
        sendJson(res, 404, { error: 'not_found', message: 'Страница не найдена.' });
      }
      return;
    }
    const ext = path.extname(target).toLowerCase();
    const body = fs.readFileSync(target);
    const isHtml = ext === '.html';
    send(res, 200, body, {
      'Content-Type': MIME[ext] || 'application/octet-stream',
      'Cache-Control': isHtml ? 'no-cache' : 'public, max-age=3600',
      ...(isHtml ? { 'Content-Security-Policy': securityHeaders()['Content-Security-Policy'] } : {})
    });
  }

  async function route(req, res) {
    let url;
    try {
      url = new URL(req.url || '/', config.baseUrl);
    } catch {
      throw new HttpError(400, 'bad_request', 'Некорректный адрес.');
    }
    const pathname = url.pathname;
    if (pathname.startsWith('/api/')) {
      await handleApi(req, res, url);
      return;
    }
    const subMatch = pathname.match(/^\/s\/([^/]+?)(?:\.json)?$/);
    if (subMatch) {
      handleSubscriptionToken(res, subMatch[1]);
      return;
    }
    serveStatic(req, res, url);
  }

  const server = http.createServer((req, res) => {
    route(req, res).catch((error) => {
      if (res.headersSent) {
        try { res.end(); } catch { /* ignore */ }
        return;
      }
      if (error instanceof HttpError) {
        sendJson(res, error.status, { error: error.code, message: error.message, ...error.extra });
        return;
      }
      logger.error('[fwdtt-website]', error);
      sendJson(res, 500, { error: 'internal_error', message: 'Внутренняя ошибка сервера. Попробуйте ещё раз.' });
    });
  });

  const outboxTimer = setInterval(() => {
    telegram.processOutbox(db, config, { fetchImpl }).catch((error) => logger.error('[telegram]', error.message));
  }, 15000);
  if (typeof outboxTimer.unref === 'function') outboxTimer.unref();
  const sessionCleanup = setInterval(() => {
    try { dbModule.deleteExpiredSessions(db); } catch { /* ignore */ }
  }, 60 * 60 * 1000);
  if (typeof sessionCleanup.unref === 'function') sessionCleanup.unref();

  server.on('close', () => {
    clearInterval(outboxTimer);
    clearInterval(sessionCleanup);
    try { db.close(); } catch { /* ignore */ }
  });

  server.app = { config, db, download, processOutbox: () => telegram.processOutbox(db, config, { fetchImpl }) };
  return server;
}

module.exports = { createApp, HttpError, RateLimiter, verifyProviderPayment, subscriptionPayload };
