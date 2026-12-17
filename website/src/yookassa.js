'use strict';

class PaymentProviderError extends Error {
  constructor(message, { status = 0, code = 'provider_error', retryable = false } = {}) {
    super(message);
    this.name = 'PaymentProviderError';
    this.status = status;
    this.code = code;
    this.retryable = retryable;
  }
}

function isConfigured(config) {
  return Boolean(config.yookassa.shopId && config.yookassa.secretKey);
}

function authHeader(config) {
  return 'Basic ' + Buffer.from(`${config.yookassa.shopId}:${config.yookassa.secretKey}`).toString('base64');
}

function formatAmount(kopecks) {
  return (kopecks / 100).toFixed(2);
}

function parseAmountToKopecks(value) {
  if (typeof value !== 'string' && typeof value !== 'number') return null;
  const normalized = String(value).trim().replace(',', '.');
  if (!/^\d+(\.\d{1,2})?$/.test(normalized)) return null;
  const [whole, frac = ''] = normalized.split('.');
  const kopecks = Number(whole) * 100 + Number((frac + '00').slice(0, 2));
  return Number.isSafeInteger(kopecks) ? kopecks : null;
}

async function request(config, method, pathname, { body, idempotenceKey, fetchImpl = fetch } = {}) {
  if (!isConfigured(config)) {
    throw new PaymentProviderError('Оплата временно недоступна: платёжный провайдер не настроен.', {
      status: 503, code: 'payments_not_configured'
    });
  }
  const headers = {
    Authorization: authHeader(config),
    Accept: 'application/json'
  };
  if (body !== undefined) headers['Content-Type'] = 'application/json';
  if (idempotenceKey) headers['Idempotence-Key'] = idempotenceKey;
  let response;
  try {
    response = await fetchImpl(`${config.yookassa.apiUrl}${pathname}`, {
      method,
      headers,
      body: body === undefined ? undefined : JSON.stringify(body),
      signal: AbortSignal.timeout(config.yookassa.timeoutMs)
    });
  } catch (error) {
    const timedOut = error && (error.name === 'TimeoutError' || error.name === 'AbortError');
    throw new PaymentProviderError(
      timedOut ? 'Платёжный провайдер не ответил вовремя. Попробуйте ещё раз.' : 'Не удалось связаться с платёжным провайдером.',
      { code: timedOut ? 'provider_timeout' : 'provider_unreachable', retryable: true }
    );
  }
  let data = null;
  const text = await response.text();
  try { data = text ? JSON.parse(text) : null; } catch { data = null; }
  if (!response.ok) {
    const description = data && typeof data.description === 'string' ? data.description : '';
    const code = data && typeof data.code === 'string' ? data.code : 'provider_error';
    throw new PaymentProviderError(
      description || `Платёжный провайдер отклонил запрос (HTTP ${response.status}).`,
      { status: response.status, code, retryable: response.status >= 500 || response.status === 429 }
    );
  }
  if (!data || typeof data !== 'object') {
    throw new PaymentProviderError('Платёжный провайдер вернул некорректный ответ.', { code: 'invalid_provider_response' });
  }
  return data;
}

function normalizeProviderPayment(data) {
  const confirmationUrl = data.confirmation && typeof data.confirmation.confirmation_url === 'string'
    ? data.confirmation.confirmation_url : '';
  return {
    id: typeof data.id === 'string' ? data.id : '',
    status: typeof data.status === 'string' ? data.status : '',
    paid: data.paid === true,
    confirmationUrl,
    amountKopecks: parseAmountToKopecks(data.amount && data.amount.value),
    currency: data.amount && typeof data.amount.currency === 'string' ? data.amount.currency : '',
    metadata: data.metadata && typeof data.metadata === 'object' ? data.metadata : {},
    createdAt: data.created_at || ''
  };
}

function buildCreatePayload(config, { payment, user }) {
  const amount = formatAmount(payment.amountKopecks);
  const payload = {
    amount: { value: amount, currency: payment.currency },
    capture: true,
    confirmation: {
      type: 'redirect',
      return_url: `${config.baseUrl}/account?payment=return`
    },
    description: 'FWDTT Premium — 1 месяц',
    metadata: {
      internal_payment_id: payment.id,
      user_id: String(user.id),
      plan_id: config.premium.id
    }
  };
  if (config.yookassa.sendReceipt) {
    payload.receipt = {
      customer: { email: user.email },
      items: [{
        description: 'FWDTT Premium — 1 месяц',
        quantity: '1.00',
        amount: { value: amount, currency: payment.currency },
        vat_code: config.yookassa.vatCode,
        payment_mode: 'full_payment',
        payment_subject: 'service'
      }]
    };
  }
  return payload;
}

async function createPayment(config, { payment, user, idempotenceKey, fetchImpl }) {
  const payload = buildCreatePayload(config, { payment, user });
  const data = await request(config, 'POST', '/v3/payments', {
    body: payload, idempotenceKey, fetchImpl
  });
  const normalized = normalizeProviderPayment(data);
  if (!normalized.id) {
    throw new PaymentProviderError('Платёжный провайдер не вернул идентификатор платежа.', { code: 'invalid_provider_response' });
  }
  return normalized;
}

async function fetchPayment(config, providerPaymentId, { fetchImpl } = {}) {
  if (!/^[A-Za-z0-9_-]{1,128}$/.test(String(providerPaymentId || ''))) {
    throw new PaymentProviderError('Некорректный идентификатор платежа.', { code: 'invalid_payment_id', status: 400 });
  }
  const data = await request(config, 'GET', `/v3/payments/${encodeURIComponent(providerPaymentId)}`, { fetchImpl });
  const normalized = normalizeProviderPayment(data);
  if (!normalized.id || normalized.id !== providerPaymentId) {
    throw new PaymentProviderError('Платёжный провайдер вернул чужой или пустой платёж.', { code: 'invalid_provider_response' });
  }
  return normalized;
}

module.exports = {
  PaymentProviderError,
  isConfigured,
  formatAmount,
  parseAmountToKopecks,
  buildCreatePayload,
  normalizeProviderPayment,
  createPayment,
  fetchPayment
};
