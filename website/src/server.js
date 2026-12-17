'use strict';

const { buildConfig } = require('./config');
const { createApp } = require('./app');

function start(overrides = {}) {
  const config = buildConfig(overrides);
  const server = createApp(overrides);
  server.listen(config.port, config.host, () => {
    const address = server.address();
    const port = typeof address === 'object' && address ? address.port : config.port;
    console.log(`[fwdtt-website] http://${config.host}:${port} (BASE_URL=${config.baseUrl})`);
    if (!config.yookassa.shopId || !config.yookassa.secretKey) {
      console.warn('[fwdtt-website] YOOKASSA_SHOP_ID / YOOKASSA_SECRET_KEY не заданы — приём платежей отключён.');
    }
    if (!config.telegram.botToken || !config.telegram.adminChatId) {
      console.warn('[fwdtt-website] Telegram-уведомления не настроены (это не влияет на работу сайта).');
    }
  });
  server.on('error', (error) => {
    console.error('[fwdtt-website] Ошибка сервера:', error.message);
    process.exitCode = 1;
  });
  const shutdown = (signal) => {
    console.log(`[fwdtt-website] ${signal}: остановка сервера…`);
    server.close(() => process.exit(0));
    setTimeout(() => process.exit(0), 5000).unref();
  };
  process.once('SIGINT', () => shutdown('SIGINT'));
  process.once('SIGTERM', () => shutdown('SIGTERM'));
  return server;
}

if (require.main === module) {
  start();
}

module.exports = { start };
