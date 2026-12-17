'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const { buildConfig } = require('../src/config');
const dbModule = require('../src/db');
const telegram = require('../src/telegram');

test('telegram enqueue splits admin and user chats and avoids duplicates', () => {
  const db = dbModule.openDatabase(':memory:');
  const ids = telegram.enqueueTelegram(db, {
    kind: 'payment',
    text: 'paid',
    adminChatId: '100',
    userChatId: '200'
  });
  assert.equal(ids.length, 2);
  const pending = dbModule.pendingNotifications(db);
  assert.equal(pending.length, 2);
  assert.deepEqual(pending.map((row) => row.chat_id), ['100', '200']);
  assert.deepEqual(pending.map((row) => row.kind), ['payment', 'payment_user']);

  const same = telegram.enqueueTelegram(db, {
    kind: 'payment',
    text: 'paid',
    adminChatId: '100',
    userChatId: '100'
  });
  assert.equal(same.length, 1);
  assert.equal(dbModule.pendingNotifications(db).length, 3);

  const none = telegram.enqueueTelegram(db, { kind: 'x', text: 'x', adminChatId: '', userChatId: '' });
  assert.deepEqual(none, []);
  db.close();
});

test('telegram processOutbox sends pending notifications and retries failures', async () => {
  const db = dbModule.openDatabase(':memory:');
  const config = buildConfig({
    env: {},
    dbPath: ':memory:',
    telegram: { botToken: 'bot-token', adminChatId: '100', apiUrl: 'https://tg.test', timeoutMs: 2000 }
  });
  assert.equal(telegram.isConfigured(config), true);
  assert.equal(telegram.isConfigured(buildConfig({ env: {}, dbPath: ':memory:', telegram: { botToken: '', adminChatId: '' } })), false);

  dbModule.enqueueNotification(db, { kind: 'support', chatId: '100', text: 'hello' });
  const calls = [];
  let failNext = false;
  const fetchImpl = async (url, init) => {
    calls.push({ url, init });
    if (failNext) {
      failNext = false;
      return new Response(JSON.stringify({ ok: false, description: 'Bad Request' }), { status: 400 });
    }
    return new Response(JSON.stringify({ ok: true }), { status: 200 });
  };

  const sent = await telegram.processOutbox(db, config, { fetchImpl });
  assert.deepEqual(sent, { sent: 1, failed: 0, pending: 0 });
  assert.equal(calls[0].url, 'https://tg.test/botbot-token/sendMessage');
  assert.equal(calls[0].init.method, 'POST');
  const payload = JSON.parse(calls[0].init.body);
  assert.equal(payload.chat_id, '100');
  assert.equal(payload.text, 'hello');

  dbModule.enqueueNotification(db, { kind: 'support', chatId: '100', text: 'retry me' });
  failNext = true;
  const failed = await telegram.processOutbox(db, config, { fetchImpl });
  assert.equal(failed.sent, 0);
  assert.equal(failed.failed, 1);
  const row = dbModule.pendingNotifications(db)[0];
  assert.equal(row.attempts, 1);
  assert.match(row.last_error, /Bad Request/);

  // Keep failing until the outbox marks the notification as failed (attempts >= 8).
  for (let i = 0; i < 12 && dbModule.pendingNotifications(db).length > 0; i++) {
    failNext = true;
    await telegram.processOutbox(db, config, { fetchImpl });
  }
  assert.equal(dbModule.pendingNotifications(db).length, 0);
  const rows = db.prepare('SELECT status, attempts FROM notifications ORDER BY id').all();
  assert.equal(rows[rows.length - 1].status, 'failed');
  assert.ok(rows[rows.length - 1].attempts >= 8);

  const notConfigured = await telegram.processOutbox(db, buildConfig({
    env: {}, dbPath: ':memory:', telegram: { botToken: '', adminChatId: '' }
  }), { fetchImpl });
  assert.deepEqual(notConfigured, { sent: 0, failed: 0, pending: 0 });

  await assert.rejects(() => telegram.sendTelegramMessage(
    buildConfig({ env: {}, dbPath: ':memory:', telegram: { botToken: '', adminChatId: '' } }),
    '100', 'x', fetchImpl
  ), /not configured/);

  assert.equal(telegram.escapeHtml('<a & "b">'), '&lt;a &amp; "b"&gt;');
  db.close();
});
