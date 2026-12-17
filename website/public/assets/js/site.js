'use strict';

(function () {
  const ICONS = {
    check: '<svg class="icon" viewBox="0 0 24 24" aria-hidden="true"><path d="M20 6 9 17l-5-5"/></svg>',
    checkCircle: '<svg class="icon" viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="12" r="9"/><path d="m8.5 12.2 2.4 2.4 4.6-4.9"/></svg>',
    alertCircle: '<svg class="icon" viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="12" r="9"/><path d="M12 8v5"/><path d="M12 16.2h.01"/></svg>',
    alertTriangle: '<svg class="icon" viewBox="0 0 24 24" aria-hidden="true"><path d="M10.3 4.2 2.8 17a2 2 0 0 0 1.7 3h15a2 2 0 0 0 1.7-3L13.7 4.2a2 2 0 0 0-3.4 0Z"/><path d="M12 9v4"/><path d="M12 16.6h.01"/></svg>',
    info: '<svg class="icon" viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="12" r="9"/><path d="M12 11v5"/><path d="M12 7.8h.01"/></svg>',
    copy: '<svg class="icon icon-sm" viewBox="0 0 24 24" aria-hidden="true"><rect x="9" y="9" width="11" height="11" rx="2"/><path d="M5 15V6a2 2 0 0 1 2-2h9"/></svg>',
    external: '<svg class="icon icon-sm" viewBox="0 0 24 24" aria-hidden="true"><path d="M14 4h6v6"/><path d="M20 4 10 14"/><path d="M18 14v4a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h4"/></svg>',
    lock: '<svg class="icon" viewBox="0 0 24 24" aria-hidden="true"><rect x="4" y="10" width="16" height="10" rx="2.5"/><path d="M8 10V7.5a4 4 0 0 1 8 0V10"/></svg>',
    card: '<svg class="icon" viewBox="0 0 24 24" aria-hidden="true"><rect x="2.5" y="5" width="19" height="14" rx="2.5"/><path d="M2.5 10h19"/></svg>'
  };

  const state = {
    config: null,
    me: null,
    user: null,
    csrfToken: null,
    subscription: null,
    payments: null,
    plan: null,
    paymentsEnabled: false
  };

  class ApiError extends Error {
    constructor(status, code, message, data) {
      super(message || 'Ошибка запроса.');
      this.name = 'ApiError';
      this.status = status;
      this.code = code || 'error';
      this.data = data || null;
    }
  }

  async function api(path, options = {}) {
    const method = options.method || 'GET';
    const headers = { Accept: 'application/json' };
    const init = { method, credentials: 'same-origin', headers };
    if (options.body !== undefined) {
      headers['Content-Type'] = 'application/json';
      init.body = JSON.stringify(options.body);
    }
    if (options.csrf) {
      if (!state.csrfToken) throw new ApiError(401, 'csrf_missing', 'Сессия не найдена. Войдите в аккаунт заново.');
      headers['X-CSRF-Token'] = state.csrfToken;
    }
    let response;
    try {
      response = await fetch(path, init);
    } catch {
      throw new ApiError(0, 'network_error', 'Нет связи с сервером. Проверьте подключение и попробуйте ещё раз.');
    }
    let data = null;
    const text = await response.text();
    if (text) {
      try {
        data = JSON.parse(text);
      } catch {
        data = null;
      }
    }
    if (!response.ok) {
      const code = data && typeof data.error === 'string' ? data.error : 'error';
      const fallback = response.status >= 500
        ? 'Внутренняя ошибка сервера. Попробуйте ещё раз чуть позже.'
        : `Ошибка запроса (${response.status}).`;
      const message = data && typeof data.message === 'string' ? data.message : fallback;
      throw new ApiError(response.status, code, message, data);
    }
    return data;
  }

  function el(tag, className, text) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text !== undefined && text !== null) node.textContent = String(text);
    return node;
  }

  function iconNode(name) {
    const span = document.createElement('span');
    span.className = 'alert-icon';
    span.innerHTML = ICONS[name] || ICONS.info;
    return span;
  }

  function applyMe(payload) {
    if (!payload || typeof payload !== 'object') return;
    state.me = payload;
    if (payload.user) state.user = payload.user;
    if (typeof payload.csrfToken === 'string') state.csrfToken = payload.csrfToken;
    if (payload.subscription !== undefined) state.subscription = payload.subscription;
    if (payload.payments !== undefined) state.payments = payload.payments;
    if (payload.plan) state.plan = payload.plan;
    if (typeof payload.paymentsEnabled === 'boolean') state.paymentsEnabled = payload.paymentsEnabled;
    renderHeaderAuth();
  }

  function initialFor(user) {
    if (!user) return '?';
    const source = String(user.name || user.email || '?').trim();
    return (source[0] || '?').toUpperCase();
  }

  function renderHeaderAuth() {
    const slot = document.querySelector('[data-auth-slot]');
    if (!slot) return;
    slot.replaceChildren();
    if (state.user) {
      const link = el('a', 'user-chip');
      link.href = '/account';
      link.title = 'Личный кабинет';
      link.appendChild(el('span', 'avatar', initialFor(state.user)));
      link.appendChild(el('span', 'user-chip-name', state.user.name || state.user.email));
      slot.appendChild(link);
    } else {
      const link = el('a', 'btn btn-ghost btn-sm', 'Войти');
      link.href = '/login';
      slot.appendChild(link);
    }
  }

  function bindNav() {
    const toggle = document.querySelector('.nav-toggle');
    const nav = document.getElementById('site-nav');
    if (!toggle || !nav) return;
    const close = () => {
      nav.classList.remove('is-open');
      toggle.setAttribute('aria-expanded', 'false');
    };
    toggle.addEventListener('click', () => {
      const open = !nav.classList.contains('is-open');
      nav.classList.toggle('is-open', open);
      toggle.setAttribute('aria-expanded', open ? 'true' : 'false');
    });
    nav.addEventListener('click', (event) => {
      if (event.target.closest('a')) close();
    });
    document.addEventListener('keydown', (event) => {
      if (event.key === 'Escape') close();
    });
    document.addEventListener('click', (event) => {
      if (!event.target.closest('.site-header')) close();
    });
    window.addEventListener('resize', () => {
      if (window.innerWidth > 960) close();
    });
  }

  function toast(message, kind = 'success') {
    let region = document.getElementById('toasts');
    if (!region) {
      region = el('div', 'toast-region');
      region.id = 'toasts';
      region.setAttribute('role', 'status');
      region.setAttribute('aria-live', 'polite');
      document.body.appendChild(region);
    }
    const item = el('div', `toast is-${kind}`);
    item.setAttribute('role', kind === 'error' ? 'alert' : 'status');
    item.appendChild(iconNode(kind === 'error' ? 'alertCircle' : 'checkCircle'));
    item.appendChild(el('span', '', message));
    region.appendChild(item);
    window.setTimeout(() => item.remove(), 4500);
  }

  function alertIconName(kind) {
    if (kind === 'error') return 'alertCircle';
    if (kind === 'warning') return 'alertTriangle';
    if (kind === 'success') return 'checkCircle';
    return 'info';
  }

  function showAlert(target, kind, content, reveal = false) {
    if (!target) return;
    const safeKind = ['error', 'warning', 'success', 'info'].includes(kind) ? kind : 'info';
    target.className = `alert alert-${safeKind}`;
    target.hidden = false;
    target.replaceChildren();
    target.appendChild(iconNode(alertIconName(safeKind)));
    const body = el('div', 'alert-body');
    if (content instanceof Node) body.appendChild(content);
    else body.textContent = String(content);
    target.appendChild(body);
    if (reveal) {
      requestAnimationFrame(() => {
        if (!target.isConnected) return;
        const rect = target.getBoundingClientRect();
        const vh = window.innerHeight || document.documentElement.clientHeight;
        if (rect.top < 8 || rect.bottom > vh - 8) {
          target.scrollIntoView({ block: 'nearest' });
        }
      });
    }
  }

  function clearAlert(target) {
    if (!target) return;
    target.hidden = true;
    target.replaceChildren();
  }

  function setBusy(button, busy) {
    if (!button) return;
    button.classList.toggle('is-busy', Boolean(busy));
    button.disabled = Boolean(busy);
    button.setAttribute('aria-busy', busy ? 'true' : 'false');
  }

  async function copyText(text) {
    const value = String(text ?? '');
    try {
      if (navigator.clipboard && window.isSecureContext) {
        await navigator.clipboard.writeText(value);
        return true;
      }
    } catch {
      /* fall through to legacy copy */
    }
    try {
      const area = document.createElement('textarea');
      area.value = value;
      area.setAttribute('readonly', '');
      area.className = 'visually-hidden';
      document.body.appendChild(area);
      area.select();
      const ok = document.execCommand('copy');
      area.remove();
      return ok;
    } catch {
      return false;
    }
  }

  function formatDate(unixSeconds) {
    const value = Number(unixSeconds);
    if (!Number.isFinite(value) || value <= 0) return '—';
    try {
      return new Intl.DateTimeFormat('ru-RU', { day: 'numeric', month: 'long', year: 'numeric' }).format(new Date(value * 1000));
    } catch {
      return new Date(value * 1000).toLocaleDateString();
    }
  }

  function formatDateTime(unixSeconds) {
    const value = Number(unixSeconds);
    if (!Number.isFinite(value) || value <= 0) return '—';
    try {
      return new Intl.DateTimeFormat('ru-RU', {
        day: 'numeric', month: 'long', year: 'numeric', hour: '2-digit', minute: '2-digit'
      }).format(new Date(value * 1000));
    } catch {
      return new Date(value * 1000).toLocaleString();
    }
  }

  function formatIsoDate(iso) {
    if (!iso) return '—';
    const date = new Date(iso);
    if (Number.isNaN(date.getTime())) return '—';
    try {
      return new Intl.DateTimeFormat('ru-RU', { day: 'numeric', month: 'long', year: 'numeric' }).format(date);
    } catch {
      return date.toLocaleDateString();
    }
  }

  function formatRub(kopecks) {
    const value = Number(kopecks);
    if (!Number.isFinite(value)) return '—';
    const rub = value / 100;
    const hasFraction = value % 100 !== 0;
    try {
      return `${new Intl.NumberFormat('ru-RU', {
        minimumFractionDigits: hasFraction ? 2 : 0,
        maximumFractionDigits: 2
      }).format(rub)} ₽`;
    } catch {
      return `${rub} ₽`;
    }
  }

  function formatNumber(value) {
    const number = Number(value);
    if (!Number.isFinite(number)) return '—';
    try {
      return new Intl.NumberFormat('ru-RU').format(number);
    } catch {
      return String(number);
    }
  }

  function formatBytes(bytes) {
    const value = Number(bytes);
    if (!Number.isFinite(value) || value <= 0) return '—';
    const units = ['Б', 'КБ', 'МБ', 'ГБ'];
    let size = value;
    let index = 0;
    while (size >= 1024 && index < units.length - 1) {
      size /= 1024;
      index += 1;
    }
    const digits = index === 0 ? 0 : size >= 10 ? 1 : 2;
    return `${size.toFixed(digits).replace(/\.0+$/, '')} ${units[index]}`;
  }

  function subscriptionStatus(status) {
    switch (status) {
      case 'active':
        return { label: 'Активна', cls: 'success' };
      case 'expired':
        return { label: 'Истекла', cls: 'warning' };
      default:
        return { label: 'Не активна', cls: 'neutral' };
    }
  }

  function paymentStatus(status) {
    switch (status) {
      case 'succeeded':
        return { label: 'Оплачен', cls: 'success' };
      case 'canceled':
        return { label: 'Отменён', cls: 'danger' };
      case 'failed':
        return { label: 'Ошибка', cls: 'danger' };
      case 'waiting_for_capture':
        return { label: 'Ожидает подтверждения', cls: 'warning' };
      case 'pending':
        return { label: 'Ожидает оплаты', cls: 'warning' };
      default:
        return { label: 'Создаётся', cls: 'neutral' };
    }
  }

  function createBadge(label, kind = 'neutral', withDot = true) {
    const badge = el('span', `badge badge-${kind}`);
    if (withDot) badge.appendChild(el('span', 'badge-dot'));
    badge.appendChild(document.createTextNode(label));
    return badge;
  }

  function safeNext(fallback = '/account') {
    const raw = new URLSearchParams(window.location.search).get('next');
    if (!raw || typeof raw !== 'string' || raw.length > 300) return fallback;
    if (!raw.startsWith('/') || raw.startsWith('//') || raw.includes('\\')) return fallback;
    try {
      const parsed = new URL(raw, window.location.origin);
      if (parsed.origin !== window.location.origin) return fallback;
      return `${parsed.pathname}${parsed.search}${parsed.hash}`;
    } catch {
      return fallback;
    }
  }

  function loginUrl(next) {
    return next ? `/login?next=${encodeURIComponent(next)}` : '/login';
  }

  function renderYear() {
    const year = document.getElementById('year');
    if (year) year.textContent = String(new Date().getFullYear());
  }

  let initPromise = null;
  function init() {
    if (initPromise) return initPromise;
    initPromise = (async () => {
      renderYear();
      bindNav();
      const configTask = api('/api/config/public')
        .then((config) => {
          state.config = config;
          if (config && config.plan) state.plan = config.plan;
          if (config && typeof config.paymentsEnabled === 'boolean') state.paymentsEnabled = config.paymentsEnabled;
        })
        .catch(() => {});
      const meTask = api('/api/me')
        .then((payload) => applyMe(payload))
        .catch((error) => {
          if (error.status !== 401) console.warn('[fwdtt] /api/me:', error.message);
        });
      await Promise.all([configTask, meTask]);
      renderHeaderAuth();
      document.documentElement.classList.add('fwdtt-ready');
      return state;
    })();
    return initPromise;
  }

  const Fwdtt = {
    state,
    ApiError,
    api,
    init,
    applyMe,
    renderHeaderAuth,
    el,
    iconNode,
    toast,
    showAlert,
    clearAlert,
    setBusy,
    copyText,
    formatDate,
    formatDateTime,
    formatIsoDate,
    formatRub,
    formatNumber,
    formatBytes,
    subscriptionStatus,
    paymentStatus,
    createBadge,
    safeNext,
    loginUrl,
    icons: ICONS
  };

  window.Fwdtt = Fwdtt;
  init();
})();
