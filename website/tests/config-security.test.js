'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');

const { buildConfig, parseLinks, loadSubscriptionLinks } = require('../src/config');
const security = require('../src/security');
const yookassa = require('../src/yookassa');

test('parseLinks understands text, JSON and object formats', () => {
  assert.deepEqual(parseLinks(''), []);
  assert.deepEqual(parseLinks('  \n '), []);
  assert.deepEqual(parseLinks('Мой сервер|wdtt://connect?token={token}\nРезерв|wdtt://backup'), [
    { name: 'Мой сервер', link: 'wdtt://connect?token={token}' },
    { name: 'Резерв', link: 'wdtt://backup' }
  ]);
  assert.deepEqual(parseLinks('A|link-a;B|link-b'), [
    { name: 'A', link: 'link-a' },
    { name: 'B', link: 'link-b' }
  ]);
  assert.deepEqual(parseLinks('wdtt://only-link'), [{ name: 'FWDTT', link: 'wdtt://only-link' }]);
  assert.deepEqual(parseLinks('[{"name":"JSON","link":"wdtt://json"},{"url":"wdtt://url"}]'), [
    { name: 'JSON', link: 'wdtt://json' },
    { name: 'FWDTT', link: 'wdtt://url' }
  ]);
  assert.deepEqual(parseLinks([{ name: '', link: 'wdtt://x' }, { name: 'skip', link: '' }, '  ']), [
    { name: 'FWDTT', link: 'wdtt://x' }
  ]);
  assert.equal(parseLinks(Array.from({ length: 60 }, (_, i) => `N${i}|link${i}`)).length, 50);
  assert.throws(() => parseLinks('[broken json'), /некорректный JSON/);
});

test('buildConfig applies defaults, overrides and loads links file', (t) => {
  const config = buildConfig({
    env: {},
    port: 4321,
    dbPath: ':memory:',
    githubRepo: 'owner/repo',
    yookassa: { shopId: 'shop', secretKey: 'secret' }
  });
  assert.equal(config.port, 4321);
  assert.equal(config.host, '127.0.0.1');
  assert.equal(config.baseUrl, 'http://localhost:4321');
  assert.equal(config.secureCookie, false);
  assert.equal(config.premium.id, 'premium');
  assert.equal(config.premium.name, 'FWDTT Premium');
  assert.equal(config.premium.priceRub, 250);
  assert.equal(config.premium.priceKopecks, 25000);
  assert.equal(config.premium.days, 30);
  assert.equal(config.premium.currency, 'RUB');
  assert.equal(config.github.repo, 'owner/repo');
  assert.equal(config.yookassa.shopId, 'shop');
  assert.equal(config.yookassa.secretKey, 'secret');
  assert.equal(config.yookassa.timeoutMs, 15000);
  assert.equal(config.telegram.adminChatId, '');
  assert.equal(yookassa.isConfigured(config), true);

  const httpsConfig = buildConfig({ env: {}, baseUrl: 'https://fwdtt.example/', port: 3000, dbPath: ':memory:' });
  assert.equal(httpsConfig.baseUrl, 'https://fwdtt.example');
  assert.equal(httpsConfig.secureCookie, true);
  assert.equal(httpsConfig.github.repo, 'nikitazsaw/fWDTT');
  assert.equal(yookassa.isConfigured(httpsConfig), false);

  const cleaned = buildConfig({ env: {}, githubRepo: 'https://github.com/Some/Repo.git', dbPath: ':memory:' });
  assert.equal(cleaned.github.repo, 'Some/Repo');

  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'fwdtt-config-'));
  t.after(() => fs.rmSync(dir, { recursive: true, force: true }));
  const linksFile = path.join(dir, 'links.txt');
  fs.writeFileSync(linksFile, 'Файл|wdtt://file-link\n', 'utf8');
  const fileConfig = buildConfig({
    env: {},
    dbPath: ':memory:',
    subscriptionLinks: '',
    subscriptionLinksFile: linksFile
  });
  assert.deepEqual(loadSubscriptionLinks(fileConfig), [{ name: 'Файл', link: 'wdtt://file-link' }]);

  const inlineConfig = buildConfig({
    env: {},
    dbPath: ':memory:',
    subscriptionLinksRaw: 'Инлайн|wdtt://inline',
    subscriptionLinksFile: linksFile
  });
  assert.deepEqual(loadSubscriptionLinks(inlineConfig), [{ name: 'Инлайн', link: 'wdtt://inline' }]);
});

test('security helpers validate emails, passwords and cookies', async () => {
  assert.equal(security.normalizeEmail('  User@Example.COM '), 'user@example.com');
  assert.equal(security.validEmail('user@example.com'), true);
  assert.equal(security.validEmail('user@example'), false);
  assert.equal(security.validEmail('bad email@example.com'), false);
  assert.equal(security.validEmail('a@b.c'), true);
  assert.equal(security.validEmail(''), false);
  assert.equal(security.validEmail(null), false);

  assert.equal(security.validatePassword('Secret123'), '');
  assert.match(security.validatePassword('short1'), /8/);
  assert.match(security.validatePassword('onlyletters'), /цифры/);
  assert.match(security.validatePassword('12345678'), /буквы/);
  assert.match(security.validatePassword('a1'.repeat(80)), /длинный/);
  assert.notEqual(security.validatePassword(null), '');

  const hash = await security.hashPassword('Secret123');
  assert.match(hash, /^scrypt\$16384\$8\$1\$/);
  assert.notEqual(hash, await security.hashPassword('Secret123'));
  assert.equal(await security.verifyPassword('Secret123', hash), true);
  assert.equal(await security.verifyPassword('Secret124', hash), false);
  assert.equal(await security.verifyPassword('Secret123', 'not-a-hash'), false);
  assert.equal(await security.verifyPassword('Secret123', 'scrypt$1$2$3$c2FsdA$a2V5'), false);
  assert.equal(await security.verifyPassword('Secret123', null), false);

  const token = security.randomToken(32);
  assert.match(token, /^[A-Za-z0-9_-]{43}$/);
  assert.notEqual(token, security.randomToken(32));
  assert.equal(security.sha256('abc'), 'ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad');
  assert.equal(security.safeEqual('abc', 'abc'), true);
  assert.equal(security.safeEqual('abc', 'abd'), false);
  assert.equal(security.safeEqual('abc', 'abcd'), false);
  assert.equal(security.safeEqual(1, '1'), false);
  assert.equal(security.safeEqual('абв', 'абв'), true);

  assert.deepEqual(security.parseCookies('a=1; fwdtt_session=abc%2Fdef; bad; =x; empty='), {
    a: '1',
    fwdtt_session: 'abc/def',
    empty: ''
  });
  assert.deepEqual(security.parseCookies(''), {});
  assert.equal(security.sanitizeText('  hi\u0000there  ', 100), 'hithere');
  assert.equal(security.sanitizeText(null), '');
  assert.equal(security.sanitizeText('123456', 3), '123');
  assert.match(security.randomId(), /^[0-9a-f-]{36}$/);
});

test('yookassa helpers build payloads and parse amounts', async () => {
  assert.equal(yookassa.formatAmount(25000), '250.00');
  assert.equal(yookassa.formatAmount(1), '0.01');
  assert.equal(yookassa.parseAmountToKopecks('250.00'), 25000);
  assert.equal(yookassa.parseAmountToKopecks('250,5'), 25050);
  assert.equal(yookassa.parseAmountToKopecks('1'), 100);
  assert.equal(yookassa.parseAmountToKopecks(12.34), 1234);
  assert.equal(yookassa.parseAmountToKopecks('250.001'), null);
  assert.equal(yookassa.parseAmountToKopecks('abc'), null);
  assert.equal(yookassa.parseAmountToKopecks('-5'), null);
  assert.equal(yookassa.parseAmountToKopecks(null), null);

  const config = buildConfig({
    env: {},
    dbPath: ':memory:',
    baseUrl: 'https://fwdtt.example',
    yookassa: { shopId: 'shop', secretKey: 'secret', apiUrl: 'https://yk.test', sendReceipt: true, vatCode: 1 }
  });
  const payment = {
    id: 'local-1',
    provider: 'yookassa',
    providerPaymentId: null,
    amountKopecks: 25000,
    currency: 'RUB',
    status: 'creating',
    planId: 'premium'
  };
  const user = { id: 7, email: 'user@example.com' };
  const payload = yookassa.buildCreatePayload(config, { payment, user });
  assert.deepEqual(payload.amount, { value: '250.00', currency: 'RUB' });
  assert.equal(payload.capture, true);
  assert.deepEqual(payload.confirmation, { type: 'redirect', return_url: 'https://fwdtt.example/account?payment=return' });
  assert.equal(payload.description, 'FWDTT Premium — 1 месяц');
  assert.deepEqual(payload.metadata, { internal_payment_id: 'local-1', user_id: '7', plan_id: 'premium' });
  assert.equal(payload.receipt.customer.email, 'user@example.com');
  assert.equal(payload.receipt.items[0].amount.value, '250.00');
  assert.equal(payload.receipt.items[0].vat_code, 1);

  const noReceipt = yookassa.buildCreatePayload(
    buildConfig({ env: {}, dbPath: ':memory:', yookassa: { shopId: 's', secretKey: 'k' } }),
    { payment, user }
  );
  assert.equal(noReceipt.receipt, undefined);

  const normalized = yookassa.normalizeProviderPayment({
    id: 'prov-1',
    status: 'pending',
    paid: false,
    confirmation: { confirmation_url: 'https://yoomoney.ru/checkout/test' },
    amount: { value: '250.00', currency: 'RUB' },
    metadata: { a: 'b' },
    created_at: '2026-01-01T00:00:00.000Z'
  });
  assert.deepEqual(normalized, {
    id: 'prov-1',
    status: 'pending',
    paid: false,
    confirmationUrl: 'https://yoomoney.ru/checkout/test',
    amountKopecks: 25000,
    currency: 'RUB',
    metadata: { a: 'b' },
    createdAt: '2026-01-01T00:00:00.000Z'
  });
});

test('yookassa createPayment/fetchPayment call provider with auth and handle errors', async () => {
  const config = buildConfig({
    env: {},
    dbPath: ':memory:',
    baseUrl: 'https://fwdtt.example',
    yookassa: { shopId: 'shop', secretKey: 'secret', apiUrl: 'https://yk.test', timeoutMs: 5000 }
  });
  const payment = { id: 'local-1', amountKopecks: 25000, currency: 'RUB', planId: 'premium' };
  const user = { id: 3, email: 'u@example.com' };
  const calls = [];
  let respond = async () => new Response(JSON.stringify({
    id: 'prov-9',
    status: 'pending',
    amount: { value: '250.00', currency: 'RUB' },
    confirmation: { confirmation_url: 'https://yoomoney.ru/checkout/payments/v2/contract?orderId=prov-9' },
    metadata: { internal_payment_id: 'local-1', user_id: '3', plan_id: 'premium' }
  }), { status: 200, headers: { 'Content-Type': 'application/json' } });
  const fetchImpl = async (url, init) => {
    calls.push({ url, init });
    return respond(url, init);
  };

  const created = await yookassa.createPayment(config, { payment, user, idempotenceKey: 'idem-1', fetchImpl });
  assert.equal(created.id, 'prov-9');
  assert.equal(created.amountKopecks, 25000);
  assert.equal(calls[0].url, 'https://yk.test/v3/payments');
  assert.equal(calls[0].init.method, 'POST');
  assert.equal(calls[0].init.headers.Authorization, `Basic ${Buffer.from('shop:secret').toString('base64')}`);
  assert.equal(calls[0].init.headers['Idempotence-Key'], 'idem-1');
  const sent = JSON.parse(calls[0].init.body);
  assert.equal(sent.metadata.internal_payment_id, 'local-1');

  const fetched = await yookassa.fetchPayment(config, 'prov-9', { fetchImpl });
  assert.equal(fetched.id, 'prov-9');
  assert.equal(calls[1].url, 'https://yk.test/v3/payments/prov-9');
  assert.equal(calls[1].init.method, 'GET');

  await assert.rejects(() => yookassa.fetchPayment(config, '../bad', { fetchImpl }), (error) => {
    assert.equal(error instanceof yookassa.PaymentProviderError, true);
    assert.equal(error.code, 'invalid_payment_id');
    return true;
  });

  respond = async () => new Response(JSON.stringify({ description: 'Чужой платёж', code: 'invalid_request' }), { status: 400 });
  await assert.rejects(() => yookassa.fetchPayment(config, 'prov-9', { fetchImpl }), (error) => {
    assert.equal(error.code, 'invalid_request');
    assert.equal(error.message, 'Чужой платёж');
    return true;
  });

  respond = async () => new Response(JSON.stringify({ id: 'different-id', status: 'pending', amount: { value: '250.00', currency: 'RUB' } }), { status: 200 });
  await assert.rejects(() => yookassa.fetchPayment(config, 'prov-9', { fetchImpl }), (error) => {
    assert.equal(error.code, 'invalid_provider_response');
    return true;
  });

  respond = async () => new Response('not json', { status: 200 });
  await assert.rejects(() => yookassa.fetchPayment(config, 'prov-9', { fetchImpl }), (error) => error.code === 'invalid_provider_response');

  const notConfigured = buildConfig({ env: {}, dbPath: ':memory:', yookassa: { shopId: '', secretKey: '' } });
  await assert.rejects(() => yookassa.createPayment(notConfigured, { payment, user, idempotenceKey: 'x', fetchImpl }), (error) => {
    assert.equal(error.code, 'payments_not_configured');
    return true;
  });

  const timeoutFetch = async () => {
    const error = new Error('timeout');
    error.name = 'TimeoutError';
    throw error;
  };
  await assert.rejects(() => yookassa.fetchPayment(config, 'prov-9', { fetchImpl: timeoutFetch }), (error) => {
    assert.equal(error.code, 'provider_timeout');
    assert.equal(error.retryable, true);
    return true;
  });

  const networkFetch = async () => { throw new Error('ECONNRESET'); };
  await assert.rejects(() => yookassa.fetchPayment(config, 'prov-9', { fetchImpl: networkFetch }), (error) => {
    assert.equal(error.code, 'provider_unreachable');
    return true;
  });

  respond = async () => new Response(JSON.stringify({ description: 'Upstream error' }), { status: 503 });
  await assert.rejects(() => yookassa.fetchPayment(config, 'prov-9', { fetchImpl }), (error) => {
    assert.equal(error.status, 503);
    assert.equal(error.retryable, true);
    return true;
  });
});
