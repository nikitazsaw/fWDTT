'use strict';

const dbModule = require('./db');

function isConfigured(config) {
  return Boolean(config.telegram.botToken);
}

async function sendTelegramMessage(config, chatId, text, fetchImpl = fetch) {
  if (!isConfigured(config)) throw new Error('Telegram is not configured');
  const response = await fetchImpl(`${config.telegram.apiUrl}/bot${config.telegram.botToken}/sendMessage`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ chat_id: String(chatId), text, disable_web_page_preview: true }),
    signal: AbortSignal.timeout(config.telegram.timeoutMs)
  });
  let data = null;
  try { data = await response.json(); } catch { data = null; }
  if (!response.ok || !data || data.ok !== true) {
    const reason = data && data.description ? data.description : `HTTP ${response.status}`;
    throw new Error(`Telegram: ${String(reason).slice(0, 300)}`);
  }
  return data;
}

function enqueueTelegram(db, { kind, text, adminChatId, userChatId }) {
  const ids = [];
  if (adminChatId) ids.push(dbModule.enqueueNotification(db, { kind, chatId: adminChatId, text }));
  if (userChatId && String(userChatId) !== String(adminChatId)) {
    ids.push(dbModule.enqueueNotification(db, { kind: kind + '_user', chatId: userChatId, text }));
  }
  return ids.filter(Boolean);
}

async function processOutbox(db, config, { fetchImpl = fetch } = {}) {
  if (!isConfigured(config)) return { sent: 0, failed: 0, pending: 0 };
  const pending = dbModule.pendingNotifications(db, 20);
  let sent = 0, failed = 0;
  for (const item of pending) {
    try {
      await sendTelegramMessage(config, item.chat_id, item.text, fetchImpl);
      dbModule.markNotification(db, item.id, { status: 'sent' });
      sent++;
    } catch (error) {
      const attempts = (item.attempts || 0) + 1;
      dbModule.markNotification(db, item.id, {
        status: attempts >= 8 ? 'failed' : 'pending',
        error: error.message
      });
      failed++;
    }
  }
  return { sent, failed, pending: dbModule.pendingNotifications(db, 1).length };
}

function escapeHtml(value) {
  return String(value).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
}

module.exports = { isConfigured, sendTelegramMessage, enqueueTelegram, processOutbox, escapeHtml };
