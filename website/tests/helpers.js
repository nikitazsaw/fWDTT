'use strict';

const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { once } = require('node:events');
const { createApp } = require('../src/app');

const silentLogger = { log() {}, warn() {}, error() {} };

async function startTestApp(t, overrides = {}, deps = {}) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'fwdtt-website-test-'));
  const dbPath = overrides.dbPath || path.join(dir, 'test.sqlite');
  const server = createApp(
    {
      baseUrl: 'https://fwdtt.example',
      dbPath,
      yookassa: { shopId: '', secretKey: '' },
      telegram: { botToken: '', adminChatId: '' },
      ...overrides
    },
    { logger: silentLogger, ...deps }
  );
  server.listen(0, '127.0.0.1');
  await once(server, 'listening');
  const base = `http://127.0.0.1:${server.address().port}`;
  t.after(async () => {
    await new Promise((resolve) => {
      server.once('close', resolve);
      server.close();
      if (typeof server.closeAllConnections === 'function') server.closeAllConnections();
    });
    try {
      fs.rmSync(dir, { recursive: true, force: true, maxRetries: 5, retryDelay: 60 });
    } catch {
      /* Windows may briefly keep WAL files locked; temp dir cleanup is best effort. */
    }
  });
  return { server, base, dir, dbPath };
}

function sessionCookieFrom(response) {
  const raw = response.headers.get('set-cookie') || '';
  const match = raw.match(/fwdtt_session=([^;]*)/);
  return match ? `fwdtt_session=${match[1]}` : '';
}

async function call(base, method, pathname, { body, cookie, csrf, headers = {}, rawBody } = {}) {
  const finalHeaders = { Accept: 'application/json', ...headers };
  if (body !== undefined) finalHeaders['Content-Type'] = 'application/json';
  if (cookie) finalHeaders.Cookie = cookie;
  if (csrf) finalHeaders['X-CSRF-Token'] = csrf;
  const payload = rawBody !== undefined ? rawBody : (body !== undefined ? JSON.stringify(body) : undefined);
  const response = await fetch(`${base}${pathname}`, { method, headers: finalHeaders, body: payload });
  const text = await response.text();
  let json = null;
  if (text) {
    try { json = JSON.parse(text); } catch { json = null; }
  }
  return { response, status: response.status, headers: response.headers, text, json, cookie: sessionCookieFrom(response) };
}

module.exports = { startTestApp, call, sessionCookieFrom };
