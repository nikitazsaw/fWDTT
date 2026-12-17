'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const { startTestApp, call } = require('./helpers');
const dbModule = require('../src/db');

function fakeGitHub(handler) {
  const calls = [];
  const fetchImpl = async (url, init = {}) => {
    calls.push({ url: String(url), init });
    return handler(String(url), init, calls.length);
  };
  return { calls, fetchImpl };
}

function releasePayload() {
  return {
    tag_name: 'v22.0.0',
    name: 'FWDTT 22.0.0',
    published_at: '2026-12-01T10:00:00Z',
    html_url: 'https://github.com/nikitazsaw/fWDTT/releases/tag/v22.0.0',
    body: 'Изменения релиза',
    prerelease: false,
    draft: false,
    assets: [{
      name: 'FWDTT-Setup-22.0.0.exe',
      size: 12345678,
      content_type: 'application/octet-stream',
      browser_download_url: 'https://github.com/nikitazsaw/fWDTT/releases/download/v22.0.0/FWDTT-Setup-22.0.0.exe'
    }]
  };
}

test('static pages, security headers and public API', async (t) => {
  const { base } = await startTestApp(t, {
    yookassa: { shopId: '', secretKey: '' },
    subscriptionLinksRaw: ''
  });

  const home = await call(base, 'GET', '/');
  assert.equal(home.status, 200);
  assert.match(home.headers.get('content-type'), /^text\/html/);
  assert.match(home.text, /FWDTT/);
  assert.match(home.headers.get('content-security-policy'), /script-src 'self'/);
  assert.match(home.headers.get('content-security-policy'), /style-src 'self'/);
  assert.doesNotMatch(home.headers.get('content-security-policy'), /unsafe-inline|unsafe-eval/);
  assert.equal(home.headers.get('x-content-type-options'), 'nosniff');
  assert.equal(home.headers.get('x-frame-options'), 'DENY');
  assert.ok(home.headers.get('referrer-policy'));

  for (const [route, needle] of [
    ['/download', 'Скачать FWDTT'],
    ['/subscription', 'Подписка FWDTT Premium'],
    ['/configs', 'Конфигурации'],
    ['/faq', 'Частые вопросы'],
    ['/support', 'Поддержка FWDTT'],
    ['/login', 'Личный кабинет FWDTT'],
    ['/account', 'Аккаунт и подписка']
  ]) {
    const page = await call(base, 'GET', route);
    assert.equal(page.status, 200, route);
    assert.match(page.text, new RegExp(needle), route);
  }

  const font = await call(base, 'GET', '/assets/fonts/inter_regular.ttf');
  assert.equal(font.status, 200);
  assert.match(font.headers.get('content-type'), /^font\/ttf/);
  assert.ok(Number(font.headers.get('content-length')) > 100000);

  const js = await call(base, 'GET', '/assets/js/site.js');
  assert.equal(js.status, 200);
  assert.match(js.headers.get('content-type'), /^text\/javascript/);
  const css = await call(base, 'GET', '/assets/css/styles.css');
  assert.equal(css.status, 200);
  assert.match(css.headers.get('content-type'), /^text\/css/);
  const robots = await call(base, 'GET', '/robots.txt');
  assert.equal(robots.status, 200);
  assert.match(robots.text, /Disallow: \/account/);

  const missing = await call(base, 'GET', '/no-such-page');
  assert.equal(missing.status, 404);
  assert.match(missing.text, /Страница не найдена/);
  assert.match(missing.headers.get('content-type'), /^text\/html/);
  assert.equal(missing.headers.get('cache-control'), 'no-store');

  const traversal = await call(base, 'GET', '/assets/..%2f..%2fsrc%2fapp.js');
  assert.equal(traversal.status, 404);
  assert.doesNotMatch(traversal.text, /createApp/);

  const evilOrigin = await call(base, 'POST', '/api/auth/register', {
    headers: { Origin: 'https://evil.example' },
    body: { name: 'Иван', email: 'ivan@example.com', password: 'Secret123' }
  });
  assert.equal(evilOrigin.status, 403);
  assert.equal(evilOrigin.json.error, 'origin_invalid');

  const badJson = await call(base, 'POST', '/api/webhooks/yookassa', { rawBody: '{broken', headers: { 'Content-Type': 'application/json' } });
  assert.equal(badJson.status, 400);
  assert.equal(badJson.json.error, 'invalid_json');

  const badWebhook = await call(base, 'POST', '/api/webhooks/yookassa', { body: { event: 'other', object: { id: 'x' } } });
  assert.equal(badWebhook.status, 400);
  assert.equal(badWebhook.json.error, 'invalid_webhook');

  const unknownWebhook = await call(base, 'POST', '/api/webhooks/yookassa', { body: { event: 'payment.succeeded', object: { id: 'unknown' } } });
  assert.equal(unknownWebhook.status, 200);
  assert.deepEqual(unknownWebhook.json, { ok: true, ignored: 'unknown_payment' });

  const health = await call(base, 'GET', '/api/health');
  assert.equal(health.status, 200);
  assert.equal(health.json.ok, true);

  const publicConfig = await call(base, 'GET', '/api/config/public');
  assert.equal(publicConfig.status, 200);
  assert.deepEqual(publicConfig.json.plan, {
    id: 'premium', name: 'FWDTT Premium', priceRub: 250, priceKopecks: 25000, currency: 'RUB', days: 30
  });
  assert.equal(publicConfig.json.paymentsEnabled, false);
  assert.equal(publicConfig.json.subscriptionLinksConfigured, false);
  assert.equal(publicConfig.json.repository, 'nikitazsaw/fWDTT');
  assert.equal(publicConfig.json.repoUrl, 'https://github.com/nikitazsaw/fWDTT');
  assert.equal(publicConfig.json.releasesUrl, 'https://github.com/nikitazsaw/fWDTT/releases');
  assert.equal(publicConfig.json.supportTelegramUrl, 'https://t.me/');
  assert.doesNotMatch(publicConfig.text, /shopId|secret|password|token/i);

  const me = await call(base, 'GET', '/api/me');
  assert.equal(me.status, 401);
  assert.equal(me.json.error, 'unauthorized');

  const options = await call(base, 'OPTIONS', '/api/me');
  assert.equal(options.status, 204);
  assert.match(options.headers.get('allow'), /POST/);

  const invalidToken = await call(base, 'GET', '/s/short');
  assert.equal(invalidToken.status, 404);
  assert.equal(invalidToken.json.error, 'subscription_not_found');

  const head = await fetch(`${base}/`, { method: 'HEAD' });
  assert.equal(head.status, 200);
  assert.equal(await head.text(), '');
});

test('registration, login, profile, CSRF, tokens, support and logout flow', async (t) => {
  const { base, server } = await startTestApp(t, {
    yookassa: { shopId: '', secretKey: '' },
    subscriptionLinksRaw: 'Мой сервер|wdtt://connect?token={token}&email={email}'
  });

  const weak = await call(base, 'POST', '/api/auth/register', {
    body: { name: 'Иван', email: 'ivan@example.com', password: 'short' }
  });
  assert.equal(weak.status, 400);
  assert.equal(weak.json.error, 'weak_password');

  const badName = await call(base, 'POST', '/api/auth/register', {
    body: { name: 'A', email: 'ivan@example.com', password: 'Secret123' }
  });
  assert.equal(badName.status, 400);
  assert.equal(badName.json.error, 'invalid_name');

  const badEmail = await call(base, 'POST', '/api/auth/register', {
    body: { name: 'Иван', email: 'bad-email', password: 'Secret123' }
  });
  assert.equal(badEmail.status, 400);
  assert.equal(badEmail.json.error, 'invalid_email');

  const registered = await call(base, 'POST', '/api/auth/register', {
    body: { name: '  Иван  ', email: 'Ivan@Example.com', password: 'Secret123' }
  });
  assert.equal(registered.status, 201);
  assert.equal(registered.json.user.email, 'ivan@example.com');
  assert.equal(registered.json.user.name, 'Иван');
  assert.equal(registered.json.user.role, 'user');
  assert.equal(registered.json.user.password_hash, undefined);
  assert.equal(registered.json.user.passwordHash, undefined);
  assert.ok(registered.json.csrfToken.length >= 20);
  assert.equal(registered.json.subscription.status, 'inactive');
  assert.equal(registered.json.subscription.active, false);
  assert.equal(registered.json.subscription.linksReady, true);
  assert.match(registered.json.subscription.url, /^https:\/\/fwdtt\.example\/s\//);
  assert.ok(registered.cookie.startsWith('fwdtt_session='));
  const setCookie = registered.headers.get('set-cookie');
  assert.match(setCookie, /HttpOnly/);
  assert.match(setCookie, /SameSite=Lax/);
  assert.match(setCookie, /Secure/);
  assert.match(setCookie, /Max-Age=2592000/);
  const userId = registered.json.user.id;

  const duplicate = await call(base, 'POST', '/api/auth/register', {
    body: { name: 'Другой', email: 'IVAN@example.com', password: 'Secret123' }
  });
  assert.equal(duplicate.status, 409);
  assert.equal(duplicate.json.error, 'email_taken');

  const wrongLogin = await call(base, 'POST', '/api/auth/login', {
    body: { email: 'ivan@example.com', password: 'WrongPass1' }
  });
  assert.equal(wrongLogin.status, 401);
  assert.equal(wrongLogin.json.error, 'invalid_credentials');

  const login = await call(base, 'POST', '/api/auth/login', {
    body: { email: 'IVAN@example.com', password: 'Secret123' }
  });
  assert.equal(login.status, 200);
  assert.equal(login.json.user.email, 'ivan@example.com');
  assert.ok(login.json.csrfToken);
  assert.ok(login.cookie.startsWith('fwdtt_session='));
  const cookie = login.cookie;
  const csrf = login.json.csrfToken;

  const me = await call(base, 'GET', '/api/me', { cookie });
  assert.equal(me.status, 200);
  assert.equal(me.json.user.id, userId);
  assert.equal(me.json.csrfToken, csrf);
  assert.equal(me.json.paymentsEnabled, false);
  assert.deepEqual(me.json.payments, []);
  assert.equal(me.json.plan.priceRub, 250);
  assert.equal(me.json.subscription.status, 'inactive');
  assert.equal(me.json.subscription.linksReady, true);

  const noCsrf = await call(base, 'PATCH', '/api/me', { cookie, body: { name: 'Без CSRF' } });
  assert.equal(noCsrf.status, 403);
  assert.equal(noCsrf.json.error, 'csrf_invalid');

  const wrongCsrf = await call(base, 'PATCH', '/api/me', { cookie, csrf: 'wrong', body: { name: 'Без CSRF' } });
  assert.equal(wrongCsrf.status, 403);

  const badTelegram = await call(base, 'PATCH', '/api/me', {
    cookie, csrf, body: { name: 'Иван Петров', telegramChatId: 'abc' }
  });
  assert.equal(badTelegram.status, 400);
  assert.equal(badTelegram.json.error, 'invalid_telegram_chat');

  const patched = await call(base, 'PATCH', '/api/me', {
    cookie, csrf, body: { name: 'Иван Петров', telegramChatId: '123456789' }
  });
  assert.equal(patched.status, 200);
  assert.equal(patched.json.user.name, 'Иван Петров');
  assert.equal(patched.json.user.telegramChatId, '123456789');
  assert.ok(patched.json.subscription);

  const cleared = await call(base, 'PATCH', '/api/me', { cookie, csrf, body: { telegramChatId: '' } });
  assert.equal(cleared.status, 200);
  assert.equal(cleared.json.user.telegramChatId, '');

  const oldToken = registered.json.subscription.token;
  const noCsrfRegen = await call(base, 'POST', '/api/subscription/regenerate', { cookie });
  assert.equal(noCsrfRegen.status, 403);
  const regenerated = await call(base, 'POST', '/api/subscription/regenerate', { cookie, csrf });
  assert.equal(regenerated.status, 200);
  assert.notEqual(regenerated.json.subscription.token, oldToken);
  assert.ok(regenerated.json.subscription.updatedAt > 0);

  const oldLink = await call(base, 'GET', `/s/${oldToken}`);
  assert.equal(oldLink.status, 404);
  assert.equal(oldLink.json.error, 'subscription_not_found');
  const inactiveLink = await call(base, 'GET', `/s/${regenerated.json.subscription.token}`);
  assert.equal(inactiveLink.status, 402);
  assert.equal(inactiveLink.json.error, 'subscription_inactive');

  const payDisabled = await call(base, 'POST', '/api/payments', { cookie, csrf, body: { planId: 'premium' } });
  assert.equal(payDisabled.status, 503);
  assert.equal(payDisabled.json.error, 'payments_not_configured');

  const syncMissing = await call(base, 'POST', '/api/payments/nope/sync', { cookie, csrf });
  assert.equal(syncMissing.status, 404);
  assert.equal(syncMissing.json.error, 'payment_not_found');

  const supportBad = await call(base, 'POST', '/api/support', {
    body: { name: 'A', email: 'bad', subject: 'x', message: 'short' }
  });
  assert.equal(supportBad.status, 400);
  assert.equal(supportBad.json.error, 'invalid_name');
  const supportBadMessage = await call(base, 'POST', '/api/support', {
    cookie, body: { name: 'Иван', email: 'ivan@example.com', subject: 'Тема', message: 'мало' }
  });
  assert.equal(supportBadMessage.status, 400);
  assert.equal(supportBadMessage.json.error, 'invalid_message');

  const support = await call(base, 'POST', '/api/support', {
    cookie,
    body: { name: 'Иван', email: 'ivan@example.com', subject: 'Не работает профиль', message: 'Подробное описание проблемы для проверки.' }
  });
  assert.equal(support.status, 201);
  assert.equal(support.json.ok, true);
  assert.ok(Number.isInteger(support.json.ticketId));
  const ticket = server.app.db.prepare('SELECT * FROM support_tickets WHERE id = ?').get(support.json.ticketId);
  assert.equal(ticket.user_id, userId);
  assert.equal(ticket.status, 'new');
  assert.equal(ticket.subject, 'Не работает профиль');

  const logoutNoCsrf = await call(base, 'POST', '/api/auth/logout', { cookie });
  assert.equal(logoutNoCsrf.status, 403);
  const logout = await call(base, 'POST', '/api/auth/logout', { cookie, csrf });
  assert.equal(logout.status, 200);
  assert.deepEqual(logout.json, { ok: true });
  assert.match(logout.headers.get('set-cookie'), /Max-Age=0/);
  const meAfterLogout = await call(base, 'GET', '/api/me', { cookie });
  assert.equal(meAfterLogout.status, 401);

  const relogin = await call(base, 'POST', '/api/auth/login', {
    body: { email: 'ivan@example.com', password: 'Secret123' }
  });
  assert.equal(relogin.status, 200);

  for (let i = 0; i < 5; i++) {
    const failed = await call(base, 'POST', '/api/auth/login', {
      body: { email: 'ivan@example.com', password: `WrongPass${i}` }
    });
    assert.equal(failed.status, 401, `attempt ${i + 1}`);
  }
  const locked = await call(base, 'POST', '/api/auth/login', {
    body: { email: 'ivan@example.com', password: 'Secret123' }
  });
  assert.equal(locked.status, 429);
  assert.equal(locked.json.error, 'account_locked');
});

test('download API caches GitHub release and subscription token returns substituted links', async (t) => {
  const fake = fakeGitHub(async () => new Response(JSON.stringify(releasePayload()), {
    status: 200,
    headers: { 'Content-Type': 'application/json' }
  }));
  const { base, server } = await startTestApp(t, {
    yookassa: { shopId: '', secretKey: '' },
    subscriptionLinksRaw: 'Мой сервер|wdtt://connect?token={token}&email={email}&uid={userId}&url={subscriptionUrl}'
  }, { fetchImpl: fake.fetchImpl });

  const config = await call(base, 'GET', '/api/config/public');
  assert.equal(config.json.subscriptionLinksConfigured, true);

  const download1 = await call(base, 'GET', '/api/download');
  assert.equal(download1.status, 200);
  assert.equal(download1.json.latest.version, '22.0.0');
  assert.equal(download1.json.latest.tag, 'v22.0.0');
  assert.equal(download1.json.latest.assets.length, 1);
  assert.equal(fake.calls.length, 1);
  assert.equal(fake.calls[0].url, 'https://api.github.com/repos/nikitazsaw/fWDTT/releases/latest');

  const download2 = await call(base, 'GET', '/api/download');
  assert.equal(download2.status, 200);
  assert.deepEqual(download2.json, download1.json);
  assert.equal(fake.calls.length, 1);

  const registered = await call(base, 'POST', '/api/auth/register', {
    body: { name: 'Иван', email: 'ivan@example.com', password: 'Secret123' }
  });
  assert.equal(registered.status, 201);
  const cookie = registered.cookie;
  const csrf = registered.json.csrfToken;
  const userId = registered.json.user.id;
  const token = registered.json.subscription.token;

  const inactive = await call(base, 'GET', `/s/${token}`);
  assert.equal(inactive.status, 402);
  assert.equal(inactive.json.error, 'subscription_inactive');

  const now = dbModule.nowSeconds();
  dbModule.createPaymentRecord(server.app.db, {
    id: 'pay-link-1',
    userId,
    provider: 'yookassa',
    providerPaymentId: 'prov-link-1',
    amountKopecks: 25000,
    currency: 'RUB',
    status: 'pending',
    planId: 'premium',
    idempotenceKey: 'idem-link-1',
    description: 'FWDTT Premium — 1 месяц',
    metadata: { internal_payment_id: 'pay-link-1', user_id: String(userId), plan_id: 'premium' }
  }, now - 10);
  const applied = dbModule.applyPaymentSuccess(server.app.db, 'prov-link-1', { days: 30, now });
  assert.equal(applied.subscription.status, 'active');

  const active = await call(base, 'GET', `/s/${token}`);
  assert.equal(active.status, 200);
  assert.equal(active.headers.get('profile-update-interval'), '1');
  assert.equal(active.headers.get('cache-control'), 'no-store, max-age=0');
  assert.equal(active.json.v, 1);
  assert.equal(active.json.name, 'FWDTT Premium');
  assert.equal(active.json.plan, 'premium');
  assert.equal(active.json.status, 'active');
  assert.equal(active.json.expiresAtUnix, applied.subscription.expires_at);
  assert.equal(active.json.expiresAt, new Date(applied.subscription.expires_at * 1000).toISOString());
  assert.ok(active.json.updatedAt);
  assert.equal(active.json.links.length, 1);
  assert.equal(active.json.links[0].name, 'Мой сервер');
  assert.equal(
    active.json.links[0].link,
    `wdtt://connect?token=${token}&email=ivan%40example.com&uid=${userId}&url=https://fwdtt.example/s/${token}`
  );
  assert.equal(active.json.notice, undefined);

  const withJsonSuffix = await call(base, 'GET', `/s/${token}.json`);
  assert.equal(withJsonSuffix.status, 200);
  assert.equal(withJsonSuffix.json.status, 'active');

  const regenerated = await call(base, 'POST', '/api/subscription/regenerate', { cookie, csrf });
  assert.equal(regenerated.status, 200);
  const newToken = regenerated.json.subscription.token;
  assert.notEqual(newToken, token);
  assert.equal(regenerated.json.subscription.linksReady, true);

  const oldLink = await call(base, 'GET', `/s/${token}`);
  assert.equal(oldLink.status, 404);
  const newLink = await call(base, 'GET', `/s/${newToken}`);
  assert.equal(newLink.status, 200);
  assert.match(newLink.json.links[0].link, new RegExp(`token=${newToken}`));

  const me = await call(base, 'GET', '/api/me', { cookie });
  assert.equal(me.status, 200);
  assert.equal(me.json.subscription.status, 'active');
  assert.equal(me.json.subscription.active, true);
  assert.ok(me.json.subscription.url.endsWith(`/s/${newToken}`));

  server.app.db.prepare('UPDATE subscriptions SET expires_at = ? WHERE user_id = ?').run(dbModule.nowSeconds() - 10, userId);
  const expiredLink = await call(base, 'GET', `/s/${newToken}`);
  assert.equal(expiredLink.status, 402);
  const meExpired = await call(base, 'GET', '/api/me', { cookie });
  assert.equal(meExpired.status, 200);
  assert.equal(meExpired.json.subscription.status, 'expired');
  assert.equal(meExpired.json.subscription.active, false);
});

test('download API falls back honestly when GitHub is unavailable', async (t) => {
  const fake = fakeGitHub(async () => new Response(JSON.stringify({ message: 'Server error' }), {
    status: 500,
    headers: { 'Content-Type': 'application/json' }
  }));
  const { base } = await startTestApp(t, { yookassa: { shopId: '', secretKey: '' } }, { fetchImpl: fake.fetchImpl });
  const res = await call(base, 'GET', '/api/download');
  assert.equal(res.status, 200);
  assert.equal(res.json.latest, null);
  assert.equal(res.json.repoUrl, 'https://github.com/nikitazsaw/fWDTT');
  assert.equal(res.json.releasesUrl, 'https://github.com/nikitazsaw/fWDTT/releases');
  assert.equal(res.json.error.code, 'github_error');
  assert.match(res.json.error.message, /HTTP 500/);
});

test('subscription payload reports configuration_pending when no links are configured', async (t) => {
  const { base, server } = await startTestApp(t, {
    yookassa: { shopId: '', secretKey: '' },
    subscriptionLinksRaw: ''
  });
  const registered = await call(base, 'POST', '/api/auth/register', {
    body: { name: 'Иван', email: 'ivan@example.com', password: 'Secret123' }
  });
  const userId = registered.json.user.id;
  const token = registered.json.subscription.token;
  const now = dbModule.nowSeconds();
  dbModule.createPaymentRecord(server.app.db, {
    id: 'pay-no-links',
    userId,
    provider: 'yookassa',
    providerPaymentId: 'prov-no-links',
    amountKopecks: 25000,
    currency: 'RUB',
    status: 'pending',
    planId: 'premium',
    idempotenceKey: 'idem-no-links',
    description: 'FWDTT Premium — 1 месяц',
    metadata: { internal_payment_id: 'pay-no-links', user_id: String(userId), plan_id: 'premium' }
  }, now);
  dbModule.applyPaymentSuccess(server.app.db, 'prov-no-links', { days: 30, now });
  const res = await call(base, 'GET', `/s/${token}`);
  assert.equal(res.status, 200);
  assert.equal(res.json.status, 'active');
  assert.deepEqual(res.json.links, []);
  assert.equal(res.json.notice, 'configuration_pending');
});

function createFakeProvider() {
  const payments = new Map();
  const calls = [];
  let sequence = 0;
  let createOverride = null;
  const json = (status, data) => new Response(JSON.stringify(data), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });

  async function fetchImpl(url, init = {}) {
    const method = init.method || 'GET';
    const fullUrl = String(url);
    const parsed = new URL(fullUrl);
    const headers = init.headers || {};
    const parsedBody = init.body ? JSON.parse(init.body) : null;
    calls.push({ url: fullUrl, method, headers, body: parsedBody });
    if (parsed.origin !== 'https://yookassa.test') return json(500, { description: 'unexpected url' });
    if (parsed.pathname === '/v3/payments' && method === 'POST') {
      if (createOverride) {
        const override = createOverride;
        createOverride = null;
        return json(override.status, override.body);
      }
      const id = `prov-${++sequence}`;
      const record = {
        id,
        status: 'pending',
        paid: false,
        amount: { ...parsedBody.amount },
        confirmation: {
          type: 'redirect',
          confirmation_url: `https://yoomoney.ru/checkout/payments/v2/contract?orderId=${id}`
        },
        metadata: { ...parsedBody.metadata },
        created_at: '2026-12-17T10:00:00.000Z'
      };
      payments.set(id, record);
      return json(200, record);
    }
    const match = parsed.pathname.match(/^\/v3\/payments\/([^/]+)$/);
    if (match && method === 'GET') {
      const record = payments.get(match[1]);
      if (!record) return json(404, { description: 'Платёж не найден' });
      return json(200, record);
    }
    return json(404, { description: 'unknown route' });
  }

  return {
    fetchImpl,
    calls,
    payments,
    set(paymentId, patch) {
      const record = payments.get(paymentId);
      if (!record) throw new Error(`missing provider payment ${paymentId}`);
      Object.assign(record, patch);
    },
    failNextCreate(status, body) {
      createOverride = { status, body };
    }
  };
}

test('full YooKassa payment flow: create, webhook, idempotency, sync renewal and mismatches', async (t) => {
  const provider = createFakeProvider();
  const { base, server } = await startTestApp(t, {
    yookassa: { shopId: 'shop-1', secretKey: 'secret-1', apiUrl: 'https://yookassa.test', timeoutMs: 3000 }
  }, { fetchImpl: provider.fetchImpl });

  const registered = await call(base, 'POST', '/api/auth/register', {
    body: { name: 'Иван', email: 'ivan@example.com', password: 'Secret123' }
  });
  assert.equal(registered.status, 201);
  const cookie = registered.cookie;
  const csrf = registered.json.csrfToken;
  const userId = registered.json.user.id;

  const me0 = await call(base, 'GET', '/api/me', { cookie });
  assert.equal(me0.status, 200);
  assert.equal(me0.json.paymentsEnabled, true);
  assert.equal(me0.json.subscription.active, false);

  const noCsrf = await call(base, 'POST', '/api/payments', { cookie, body: { planId: 'premium' } });
  assert.equal(noCsrf.status, 403);
  assert.equal(noCsrf.json.error, 'csrf_invalid');

  const unknownPlan = await call(base, 'POST', '/api/payments', { cookie, csrf, body: { planId: 'gold' } });
  assert.equal(unknownPlan.status, 400);
  assert.equal(unknownPlan.json.error, 'unknown_plan');

  const created = await call(base, 'POST', '/api/payments', { cookie, csrf, body: { planId: 'premium' } });
  assert.equal(created.status, 201);
  assert.equal(created.json.reused, false);
  const p1 = created.json.payment;
  assert.equal(p1.status, 'pending');
  assert.equal(p1.amount, 250);
  assert.equal(p1.amountKopecks, 25000);
  assert.equal(p1.currency, 'RUB');
  assert.equal(p1.planId, 'premium');
  assert.match(p1.description, /FWDTT Premium/);
  assert.equal(p1.confirmationUrl, 'https://yoomoney.ru/checkout/payments/v2/contract?orderId=prov-1');
  assert.equal(provider.calls.length, 1);
  const createCall = provider.calls[0];
  assert.equal(createCall.url, 'https://yookassa.test/v3/payments');
  assert.equal(createCall.method, 'POST');
  assert.equal(createCall.headers.Authorization, `Basic ${Buffer.from('shop-1:secret-1').toString('base64')}`);
  assert.ok(createCall.headers['Idempotence-Key'].length > 10);
  assert.equal(createCall.body.amount.value, '250.00');
  assert.equal(createCall.body.amount.currency, 'RUB');
  assert.equal(createCall.body.capture, true);
  assert.equal(createCall.body.confirmation.return_url, 'https://fwdtt.example/account?payment=return');
  assert.equal(createCall.body.metadata.internal_payment_id, p1.id);
  assert.equal(createCall.body.metadata.user_id, String(userId));
  assert.equal(createCall.body.metadata.plan_id, 'premium');
  assert.equal(createCall.body.receipt, undefined);

  const reused = await call(base, 'POST', '/api/payments', { cookie, csrf, body: { planId: 'premium' } });
  assert.equal(reused.status, 200);
  assert.equal(reused.json.reused, true);
  assert.equal(reused.json.payment.id, p1.id);
  assert.equal(provider.calls.length, 1);

  const mePending = await call(base, 'GET', '/api/me', { cookie });
  assert.equal(mePending.json.payments.length, 1);
  assert.equal(mePending.json.payments[0].status, 'pending');
  assert.match(mePending.json.payments[0].confirmationUrl, /^https:\/\/yoomoney\.ru\//);
  assert.equal(mePending.json.subscription.active, false);

  const unknownWebhook = await call(base, 'POST', '/api/webhooks/yookassa', {
    body: { event: 'payment.succeeded', object: { id: 'prov-unknown' } }
  });
  assert.equal(unknownWebhook.status, 200);
  assert.deepEqual(unknownWebhook.json, { ok: true, ignored: 'unknown_payment' });
  assert.equal(provider.calls.length, 1);

  // A webhook whose fetched provider amount disagrees with the local payment must be ignored.
  provider.set('prov-1', { status: 'succeeded', paid: true, amount: { value: '1.00', currency: 'RUB' } });
  const mismatchWebhook = await call(base, 'POST', '/api/webhooks/yookassa', {
    body: { event: 'payment.succeeded', object: { id: 'prov-1' } }
  });
  assert.equal(mismatchWebhook.status, 200);
  assert.deepEqual(mismatchWebhook.json, { ok: true, ignored: 'verification_failed' });
  assert.equal(provider.calls.length, 2);
  const meAfterMismatch = await call(base, 'GET', '/api/me', { cookie });
  assert.equal(meAfterMismatch.json.subscription.active, false);
  assert.equal(meAfterMismatch.json.payments.find((p) => p.id === p1.id).status, 'pending');

  provider.set('prov-1', { status: 'succeeded', paid: true, amount: { value: '250.00', currency: 'RUB' } });
  const successWebhook = await call(base, 'POST', '/api/webhooks/yookassa', {
    body: { event: 'payment.succeeded', object: { id: 'prov-1' } }
  });
  assert.equal(successWebhook.status, 200);
  assert.deepEqual(successWebhook.json, { ok: true });
  assert.equal(provider.calls.length, 3);

  const meActive = await call(base, 'GET', '/api/me', { cookie });
  assert.equal(meActive.status, 200);
  assert.equal(meActive.json.subscription.status, 'active');
  assert.equal(meActive.json.subscription.active, true);
  const firstExpiry = meActive.json.subscription.expiresAt;
  const nowSec = dbModule.nowSeconds();
  assert.ok(firstExpiry >= nowSec + 30 * 86400 - 15 && firstExpiry <= nowSec + 30 * 86400 + 15, 'first expiry ~ now + 30 days');
  const paid1 = meActive.json.payments.find((p) => p.id === p1.id);
  assert.equal(paid1.status, 'succeeded');
  assert.equal(paid1.confirmationUrl, '');
  assert.ok(paid1.paidAt > 0);
  assert.ok(meActive.json.subscription.url.endsWith(`/s/${meActive.json.subscription.token}`));

  // Duplicate webhook must not extend the subscription again.
  const duplicateWebhook = await call(base, 'POST', '/api/webhooks/yookassa', {
    body: { event: 'payment.succeeded', object: { id: 'prov-1' } }
  });
  assert.equal(duplicateWebhook.status, 200);
  const meAfterDuplicate = await call(base, 'GET', '/api/me', { cookie });
  assert.equal(meAfterDuplicate.json.subscription.expiresAt, firstExpiry);
  assert.equal(meAfterDuplicate.json.payments.length, 1);
  const webhookRows = server.app.db.prepare('SELECT * FROM webhook_events').all();
  assert.ok(webhookRows.length >= 2);

  // Second payment: status stays pending until provider confirms, then sync extends by 30 days.
  const secondCreated = await call(base, 'POST', '/api/payments', { cookie, csrf, body: { planId: 'premium' } });
  assert.equal(secondCreated.status, 201);
  assert.equal(secondCreated.json.reused, false);
  const p2 = secondCreated.json.payment;
  assert.notEqual(p2.id, p1.id);
  assert.equal(p2.status, 'pending');
  assert.match(p2.confirmationUrl, /orderId=prov-2/);

  const syncPending = await call(base, 'POST', `/api/payments/${p2.id}/sync`, { cookie, csrf });
  assert.equal(syncPending.status, 200);
  assert.equal(syncPending.json.payment.status, 'pending');
  assert.equal(syncPending.json.subscription.expiresAt, firstExpiry);

  provider.set('prov-2', { status: 'succeeded', paid: true });
  const syncSuccess = await call(base, 'POST', `/api/payments/${p2.id}/sync`, { cookie, csrf });
  assert.equal(syncSuccess.status, 200);
  assert.equal(syncSuccess.json.payment.status, 'succeeded');
  assert.equal(syncSuccess.json.subscription.expiresAt, firstExpiry + 30 * 86400);

  // Third payment: provider data mismatch on sync is rejected without extending the subscription.
  const thirdCreated = await call(base, 'POST', '/api/payments', { cookie, csrf, body: { planId: 'premium' } });
  assert.equal(thirdCreated.status, 201);
  const p3 = thirdCreated.json.payment;
  provider.set('prov-3', { status: 'succeeded', paid: true, amount: { value: '999.00', currency: 'RUB' } });
  const syncMismatch = await call(base, 'POST', `/api/payments/${p3.id}/sync`, { cookie, csrf });
  assert.equal(syncMismatch.status, 409);
  assert.equal(syncMismatch.json.error, 'payment_verification_failed');
  const meAfterSyncMismatch = await call(base, 'GET', '/api/me', { cookie });
  assert.equal(meAfterSyncMismatch.json.subscription.expiresAt, firstExpiry + 30 * 86400);
  assert.equal(meAfterSyncMismatch.json.payments.find((p) => p.id === p3.id).status, 'pending');

  provider.set('prov-3', { status: 'canceled', paid: false, amount: { value: '250.00', currency: 'RUB' } });
  const syncCanceled = await call(base, 'POST', `/api/payments/${p3.id}/sync`, { cookie, csrf });
  assert.equal(syncCanceled.status, 200);
  assert.equal(syncCanceled.json.payment.status, 'canceled');
  assert.equal(syncCanceled.json.payment.confirmationUrl, '');
  assert.equal(syncCanceled.json.subscription.expiresAt, firstExpiry + 30 * 86400);

  // Provider create failure: API returns honest error and marks the local payment as failed.
  provider.failNextCreate(400, { code: 'invalid_credentials', description: 'Неверные ключи магазина' });
  const failedCreate = await call(base, 'POST', '/api/payments', { cookie, csrf, body: { planId: 'premium' } });
  assert.equal(failedCreate.status, 502);
  assert.equal(failedCreate.json.error, 'invalid_credentials');
  assert.equal(failedCreate.json.message, 'Неверные ключи магазина');
  const meAfterFailure = await call(base, 'GET', '/api/me', { cookie });
  assert.equal(meAfterFailure.json.payments.length, 4);
  assert.equal(meAfterFailure.json.payments.filter((p) => p.status === 'failed').length, 1);
  assert.equal(meAfterFailure.json.subscription.expiresAt, firstExpiry + 30 * 86400);

  // The failed create must not have produced an outbox message because Telegram is disabled.
  const notifications = server.app.db.prepare('SELECT COUNT(*) AS count FROM notifications').get();
  assert.equal(notifications.count, 0);
});
