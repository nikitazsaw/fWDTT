'use strict';

const fs = require('node:fs');
const path = require('node:path');

const ROOT = path.resolve(__dirname, '..');

function parseEnvFile(text) {
  const result = {};
  for (const rawLine of text.split(/\r?\n/)) {
    const line = rawLine.trim();
    if (!line || line.startsWith('#')) continue;
    const eq = line.indexOf('=');
    if (eq <= 0) continue;
    const key = line.slice(0, eq).trim();
    let value = line.slice(eq + 1).trim();
    if ((value.startsWith('"') && value.endsWith('"')) || (value.startsWith("'") && value.endsWith("'"))) {
      value = value.slice(1, -1).replace(/\\n/g, '\n');
    }
    result[key] = value;
  }
  return result;
}

function loadDotEnv(file) {
  if (!fs.existsSync(file)) return;
  let parsed;
  try {
    parsed = parseEnvFile(fs.readFileSync(file, 'utf8'));
  } catch {
    return;
  }
  for (const [key, value] of Object.entries(parsed)) {
    if (process.env[key] === undefined) process.env[key] = value;
  }
}

loadDotEnv(path.join(ROOT, '.env'));

function bool(value, fallback = false) {
  if (value === undefined || value === null || value === '') return fallback;
  if (typeof value === 'boolean') return value;
  return ['1', 'true', 'yes', 'on'].includes(String(value).trim().toLowerCase());
}

function trimSlash(value) {
  return String(value || '').trim().replace(/\/+$/, '');
}

function cleanRepo(value) {
  return String(value || '')
    .trim()
    .replace(/^https?:\/\/github\.com\//i, '')
    .replace(/\.git$/i, '')
    .replace(/^\/+|\/+$/g, '');
}

/**
 * Accepts:
 *  - JSON array of strings or {name, link}
 *  - newline or ";" separated lines: "Название|ссылка" or just "ссылка"
 */
function parseLinks(raw) {
  if (!raw) return [];
  let input = raw;
  if (typeof raw === 'string') {
    const trimmed = raw.trim();
    if (!trimmed) return [];
    if (trimmed.startsWith('[')) {
      try {
        input = JSON.parse(trimmed);
      } catch {
        throw new Error('FWDTT_SUBSCRIPTION_LINKS содержит некорректный JSON');
      }
    } else {
      input = trimmed.split(/\r?\n|;/).map((part) => part.trim()).filter(Boolean);
    }
  }
  if (!Array.isArray(input)) return [];
  const result = [];
  for (const item of input) {
    if (typeof item === 'string') {
      const value = item.trim();
      if (!value) continue;
      const sep = value.indexOf('|');
      if (sep > 0) {
        const name = value.slice(0, sep).trim();
        const link = value.slice(sep + 1).trim();
        if (link) result.push({ name: name || 'FWDTT', link });
      } else {
        result.push({ name: 'FWDTT', link: value });
      }
    } else if (item && typeof item === 'object') {
      const link = String(item.link || item.url || '').trim();
      if (link) result.push({ name: String(item.name || 'FWDTT').trim() || 'FWDTT', link });
    }
  }
  return result.slice(0, 50);
}

function readLinksFile(file) {
  if (!file) return [];
  try {
    if (!fs.existsSync(file)) return [];
    return parseLinks(fs.readFileSync(file, 'utf8'));
  } catch {
    return [];
  }
}

function buildConfig(overrides = {}) {
  const env = { ...process.env, ...(overrides.env || {}) };
  if (overrides.dotEnv === false) {
    // Tests pass explicit values. .env was already loaded above, overrides win below.
  }
  const port = Number(overrides.port ?? env.PORT ?? 3000);
  const baseUrl = trimSlash(overrides.baseUrl ?? env.BASE_URL ?? `http://localhost:${port}`);
  const secureCookie = bool(overrides.secureCookie ?? env.SESSION_COOKIE_SECURE, baseUrl.startsWith('https://'));
  const dbPath = overrides.dbPath ?? env.DB_PATH ?? path.join(ROOT, 'data', 'fwdtt.sqlite');
  const linksFileRaw = overrides.subscriptionLinksFile ?? env.FWDTT_SUBSCRIPTION_LINKS_FILE ?? '';
  const linksFile = linksFileRaw ? path.resolve(ROOT, linksFileRaw) : '';
  const inlineLinks = overrides.subscriptionLinks !== undefined
    ? overrides.subscriptionLinks
    : (env.FWDTT_SUBSCRIPTION_LINKS || '');

  return {
    rootDir: ROOT,
    publicDir: overrides.publicDir ?? path.join(ROOT, 'public'),
    host: overrides.host ?? env.HOST ?? '127.0.0.1',
    port,
    baseUrl,
    dbPath: path.resolve(ROOT, dbPath),
    secureCookie,
    trustProxy: bool(overrides.trustProxy ?? env.TRUST_PROXY, false),
    sessionTtlDays: Number(overrides.sessionTtlDays ?? env.SESSION_TTL_DAYS ?? 30),
    premium: {
      id: 'premium',
      name: 'FWDTT Premium',
      priceRub: 250,
      priceKopecks: 25000,
      currency: 'RUB',
      days: 30
    },
    github: {
      repo: cleanRepo(overrides.githubRepo ?? env.GITHUB_REPO ?? 'nikitazsaw/fWDTT'),
      token: overrides.githubToken ?? env.GITHUB_TOKEN ?? '',
      apiUrl: trimSlash(overrides.githubApiUrl ?? env.GITHUB_API_URL ?? 'https://api.github.com'),
      cacheTtlMs: Number(overrides.githubCacheTtlMs ?? env.GITHUB_CACHE_TTL_MS ?? 5 * 60 * 1000)
    },
    yookassa: {
      shopId: overrides.yookassa?.shopId ?? env.YOOKASSA_SHOP_ID ?? '',
      secretKey: overrides.yookassa?.secretKey ?? env.YOOKASSA_SECRET_KEY ?? '',
      apiUrl: trimSlash(overrides.yookassa?.apiUrl ?? env.YOOKASSA_API_URL ?? 'https://api.yookassa.ru'),
      sendReceipt: bool(overrides.yookassa?.sendReceipt ?? env.YOOKASSA_SEND_RECEIPT, false),
      vatCode: Number(overrides.yookassa?.vatCode ?? env.YOOKASSA_VAT_CODE ?? 1),
      timeoutMs: Number(overrides.yookassa?.timeoutMs ?? 15000)
    },
    telegram: {
      botToken: overrides.telegram?.botToken ?? env.TELEGRAM_BOT_TOKEN ?? '',
      adminChatId: String(overrides.telegram?.adminChatId ?? env.TELEGRAM_ADMIN_CHAT_ID ?? '').trim(),
      apiUrl: trimSlash(overrides.telegram?.apiUrl ?? env.TELEGRAM_API_URL ?? 'https://api.telegram.org'),
      timeoutMs: Number(overrides.telegram?.timeoutMs ?? 10000)
    },
    supportTelegramUrl: overrides.supportTelegramUrl ?? env.SUPPORT_TELEGRAM_URL ?? 'https://t.me/',
    subscriptionLinks: parseLinks(overrides.subscriptionLinksRaw ?? inlineLinks),
    subscriptionLinksFile: linksFile,
    adminEmails: String(overrides.adminEmails ?? env.ADMIN_EMAILS ?? '').split(',').map((v) => v.trim().toLowerCase()).filter(Boolean)
  };
}

function loadSubscriptionLinks(config) {
  if (Array.isArray(config.subscriptionLinks) && config.subscriptionLinks.length > 0) return config.subscriptionLinks;
  if (config.subscriptionLinksFile) return readLinksFile(config.subscriptionLinksFile);
  return [];
}

module.exports = { buildConfig, parseLinks, loadSubscriptionLinks, ROOT };
