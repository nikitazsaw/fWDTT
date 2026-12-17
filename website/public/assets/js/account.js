'use strict';

(function () {
  const F = window.Fwdtt;

  function planInfo() {
    return F.state.plan || (F.state.me && F.state.me.plan) || { id: 'premium', name: 'FWDTT Premium', priceRub: 250, priceKopecks: 25000, days: 30 };
  }

  function paymentsList() {
    return Array.isArray(F.state.payments) ? F.state.payments : [];
  }

  function initialFor(user) {
    const source = String((user && (user.name || user.email)) || '?').trim();
    return (source[0] || '?').toUpperCase();
  }

  function copyButton(value, label = 'Копировать') {
    const button = F.el('button', 'btn btn-secondary btn-sm');
    button.type = 'button';
    button.appendChild(F.iconNode('copy'));
    button.appendChild(document.createTextNode(label));
    button.addEventListener('click', async () => {
      if (!value) return;
      const ok = await F.copyText(value);
      F.toast(ok ? 'Скопировано в буфер обмена.' : 'Не удалось скопировать. Выделите текст вручную.', ok ? 'success' : 'error');
    });
    return button;
  }

  function renderProfile() {
    const user = F.state.user;
    if (!user) return;
    const avatar = document.getElementById('profile-avatar');
    const nameView = document.getElementById('profile-name');
    const emailView = document.getElementById('profile-email');
    const nameInput = document.getElementById('profile-input-name');
    const tgInput = document.getElementById('profile-input-telegram');
    if (avatar) avatar.textContent = initialFor(user);
    if (nameView) nameView.textContent = user.name || 'Без имени';
    if (emailView) emailView.textContent = user.email || '—';
    if (nameInput) nameInput.value = user.name || '';
    if (tgInput) tgInput.value = user.telegramChatId || '';
  }

  function renderSubscription() {
    const body = document.getElementById('sub-body');
    const badgeSlot = document.getElementById('sub-badge-slot');
    const planName = document.getElementById('sub-plan-name');
    if (!body || !badgeSlot) return;
    const plan = planInfo();
    const sub = F.state.subscription;
    const active = Boolean(sub && sub.status === 'active' && sub.active);
    const status = F.subscriptionStatus(active ? 'active' : (sub ? sub.status : 'inactive'));

    if (planName) planName.textContent = plan.name || 'FWDTT Premium';
    badgeSlot.replaceChildren(F.createBadge(status.label, active ? 'success' : status.cls));
    body.replaceChildren();

    let expiryText = 'Не активна';
    let hintText = `Оформите ${plan.name || 'FWDTT Premium'} на ${plan.days} дней. После подтверждения оплаты здесь появится срок действия и персональная ссылка подписки.`;
    if (active && sub) {
      expiryText = F.formatDate(sub.expiresAt);
      hintText = `Подписка активна до ${F.formatDateTime(sub.expiresAt)}. Продление добавит ещё ${plan.days} дней к текущему сроку.`;
    } else if (sub && sub.status === 'expired') {
      expiryText = 'Срок действия истёк';
      hintText = `Подписка истекла ${F.formatDate(sub.expiresAt)}. Продлите её, чтобы снова получить доступ к конфигурациям.`;
    }

    body.appendChild(F.el('div', 'sub-expiry', expiryText));
    body.appendChild(F.el('p', 'text-muted text-small', hintText));

    if (active && sub && sub.url) {
      const linkRow = F.el('div', 'copy-row');
      linkRow.classList.add('mt-16');
      linkRow.appendChild(F.el('code', 'code-box', sub.url));
      linkRow.appendChild(copyButton(sub.url));
      body.appendChild(linkRow);
    }

    const details = F.el('dl', 'kv');
    details.classList.add('mt-16');
    const planRow = F.el('div', 'kv-row');
    planRow.appendChild(F.el('dt', '', 'Тариф'));
    planRow.appendChild(F.el('dd', '', `${plan.name || 'FWDTT Premium'} · ${F.formatRub(plan.priceKopecks)} / ${plan.days} дней`));
    details.appendChild(planRow);
    if (active && sub) {
      const startedRow = F.el('div', 'kv-row');
      startedRow.appendChild(F.el('dt', '', 'Подписка оформлена'));
      startedRow.appendChild(F.el('dd', '', F.formatDateTime(sub.startedAt)));
      details.appendChild(startedRow);
    }
    body.appendChild(details);

    const actions = F.el('div', 'form-actions');
    if (active) {
      const configs = F.el('a', 'btn btn-primary btn-sm', 'Открыть конфигурации');
      configs.href = '/configs';
      actions.appendChild(configs);
      const extend = F.el('a', 'btn btn-outline btn-sm', 'Продлить подписку');
      extend.href = '/subscription';
      actions.appendChild(extend);
    } else {
      const pay = F.el('a', 'btn btn-primary btn-sm', sub && sub.status === 'expired' ? 'Продлить подписку' : 'Оформить подписку');
      pay.href = '/subscription';
      actions.appendChild(pay);
      const faq = F.el('a', 'btn btn-ghost btn-sm', 'Как проходит оплата');
      faq.href = '/faq#payment';
      actions.appendChild(faq);
    }
    body.appendChild(actions);

    if (F.state.paymentsEnabled === false) {
      const alert = F.el('div', 'alert alert-warning');
      alert.classList.add('mt-16');
      F.showAlert(alert, 'warning', 'Приём платежей сейчас не подключён администратором. Оформление и продление подписки временно недоступны — деньги не списываются.');
      body.appendChild(alert);
    }
  }

  function renderPayments() {
    const body = document.getElementById('payments-body');
    const countEl = document.getElementById('payments-count');
    if (!body) return;
    const payments = paymentsList();
    if (countEl) countEl.textContent = String(payments.length);
    body.replaceChildren();

    if (payments.length === 0) {
      const empty = F.el('div', 'table-empty');
      empty.appendChild(F.el('p', '', 'Платежей пока нет.'));
      const link = F.el('a', 'text-link', 'Перейти к подписке');
      link.href = '/subscription';
      const p = F.el('p', 'mt-8');
      p.appendChild(link);
      empty.appendChild(p);
      body.appendChild(empty);
      return;
    }

    const wrap = F.el('div', 'table-wrap');
    const table = F.el('table', 'table');
    const thead = document.createElement('thead');
    const headRow = document.createElement('tr');
    for (const title of ['Дата', 'Описание', 'Сумма', 'Статус', '']) {
      const th = document.createElement('th');
      th.scope = 'col';
      th.textContent = title;
      headRow.appendChild(th);
    }
    thead.appendChild(headRow);
    table.appendChild(thead);

    const tbody = document.createElement('tbody');
    for (const payment of payments) {
      const row = document.createElement('tr');

      const dateCell = F.el('td', 'cell-muted', F.formatDateTime(payment.createdAt));
      dateCell.dataset.label = 'Дата';
      row.appendChild(dateCell);

      const descCell = F.el('td', 'cell-strong', payment.description || 'FWDTT Premium');
      descCell.dataset.label = 'Описание';
      row.appendChild(descCell);

      const amount = Number.isFinite(Number(payment.amountKopecks))
        ? payment.amountKopecks
        : Math.round(Number(payment.amount) * 100);
      const amountCell = F.el('td', '', F.formatRub(amount));
      amountCell.dataset.label = 'Сумма';
      row.appendChild(amountCell);

      const statusInfo = F.paymentStatus(payment.status);
      const statusCell = F.el('td');
      statusCell.dataset.label = 'Статус';
      statusCell.appendChild(F.createBadge(statusInfo.label, statusInfo.cls));
      row.appendChild(statusCell);

      const actionCell = F.el('td');
      actionCell.dataset.label = 'Действие';
      if (payment.status === 'pending' || payment.status === 'waiting_for_capture') {
        const check = F.el('button', 'btn btn-secondary btn-sm', 'Проверить');
        check.type = 'button';
        check.addEventListener('click', async () => {
          F.setBusy(check, true);
          const ok = await syncPayment(payment.id);
          if (!ok) F.setBusy(check, false);
        });
        actionCell.appendChild(check);
      } else if (payment.status === 'canceled' || payment.status === 'failed') {
        const retry = F.el('a', 'btn btn-ghost btn-sm', 'Оплатить снова');
        retry.href = '/subscription';
        actionCell.appendChild(retry);
      } else {
        actionCell.classList.add('cell-dash');
        actionCell.appendChild(F.el('span', 'text-muted-2', '—'));
      }
      row.appendChild(actionCell);
      tbody.appendChild(row);
    }
    table.appendChild(tbody);
    wrap.appendChild(table);
    body.appendChild(wrap);
  }

  function applyPaymentUpdate(payment, subscription) {
    if (subscription !== undefined) F.state.subscription = subscription;
    if (payment) {
      if (!Array.isArray(F.state.payments)) F.state.payments = [];
      const index = F.state.payments.findIndex((item) => item.id === payment.id);
      if (index >= 0) F.state.payments[index] = payment;
      else F.state.payments.unshift(payment);
      if (F.state.me && Array.isArray(F.state.me.payments)) {
        const meIndex = F.state.me.payments.findIndex((item) => item.id === payment.id);
        if (meIndex >= 0) F.state.me.payments[meIndex] = payment;
        else F.state.me.payments.unshift(payment);
      }
    }
  }

  async function refreshMe() {
    try {
      const me = await F.api('/api/me');
      F.applyMe(me);
      return true;
    } catch (error) {
      if (error.status === 401) {
        window.location.assign(F.loginUrl('/account'));
        return false;
      }
      F.toast(error.message || 'Не удалось обновить данные аккаунта.', 'error');
      return false;
    }
  }

  async function syncPayment(paymentId) {
    const alertBox = document.getElementById('account-alert');
    F.clearAlert(alertBox);
    try {
      const result = await F.api(`/api/payments/${encodeURIComponent(paymentId)}/sync`, {
        method: 'POST',
        csrf: true
      });
      const payment = result && result.payment;
      if (!payment) throw new F.ApiError(500, 'invalid_response', 'Сервер не вернул данные платежа.');
      applyPaymentUpdate(payment, result.subscription);
      await refreshMe();
      renderSubscription();
      renderPayments();
      if (payment.status === 'succeeded') {
        F.showAlert(alertBox, 'success', 'Платёж подтверждён — подписка FWDTT Premium активна.', true);
        F.toast('Оплата подтверждена.');
      } else if (payment.status === 'canceled') {
        F.showAlert(alertBox, 'warning', 'Платёж отменён. Подписка не продлена, деньги не списаны.', true);
      } else if (payment.status === 'failed') {
        F.showAlert(alertBox, 'error', 'Платёж не прошёл. Попробуйте оформить его заново.', true);
      } else {
        F.showAlert(alertBox, 'info', 'Платёж пока ожидает подтверждения. Если вы уже оплатили, проверьте статус ещё раз через минуту.', true);
      }
      return true;
    } catch (error) {
      if (error.status === 401) {
        window.location.assign(F.loginUrl('/account'));
        return false;
      }
      F.showAlert(alertBox, 'error', error.message || 'Не удалось проверить статус платежа.', true);
      return false;
    }
  }

  async function handlePaymentReturn() {
    const params = new URLSearchParams(window.location.search);
    if (params.get('payment') !== 'return') return;
    params.delete('payment');
    const query = params.toString();
    try {
      window.history.replaceState(null, '', `${window.location.pathname}${query ? `?${query}` : ''}${window.location.hash}`);
    } catch {
      /* ignore */
    }
    const alertBox = document.getElementById('account-alert');
    const pending = paymentsList().find((payment) => payment.status === 'pending' || payment.status === 'waiting_for_capture');
    if (!pending) {
      const succeeded = paymentsList().find((payment) => payment.status === 'succeeded');
      F.showAlert(
        alertBox,
        succeeded ? 'success' : 'info',
        succeeded
          ? 'Подписка активна. Спасибо за оплату FWDTT Premium!'
          : 'Если вы завершили оплату, статус появится здесь после подтверждения ЮKassa. Нажмите «Обновить» чуть позже.',
        true
      );
      return;
    }
    F.showAlert(alertBox, 'info', 'Проверяем статус платежа у ЮKassa…');
    await syncPayment(pending.id);
  }

  function bindProfileForm() {
    const form = document.getElementById('profile-form');
    const alertBox = document.getElementById('profile-alert');
    if (!form) return;
    const nameInput = document.getElementById('profile-input-name');
    const tgInput = document.getElementById('profile-input-telegram');
    for (const input of [nameInput, tgInput]) {
      if (input) input.addEventListener('input', () => F.clearAlert(alertBox));
    }
    form.addEventListener('submit', async (event) => {
      event.preventDefault();
      F.clearAlert(alertBox);
      const name = String(nameInput ? nameInput.value : '').trim();
      const telegramChatId = String(tgInput ? tgInput.value : '').trim();
      if (name.length < 2) {
        F.showAlert(alertBox, 'error', 'Укажите имя (не менее 2 символов).');
        if (nameInput) nameInput.focus();
        return;
      }
      if (telegramChatId && !/^-?\d{5,20}$/.test(telegramChatId)) {
        F.showAlert(alertBox, 'error', 'Telegram chat ID должен состоять из цифр (возможен знак минус).');
        if (tgInput) tgInput.focus();
        return;
      }
      const button = document.getElementById('profile-save');
      F.setBusy(button, true);
      try {
        const result = await F.api('/api/me', {
          method: 'PATCH',
          csrf: true,
          body: { name, telegramChatId }
        });
        if (result && result.user) F.state.user = result.user;
        if (result && result.subscription !== undefined) F.state.subscription = result.subscription;
        if (F.state.me) {
          if (result && result.user) F.state.me.user = result.user;
          if (result && result.subscription !== undefined) F.state.me.subscription = result.subscription;
        }
        renderProfile();
        renderSubscription();
        F.renderHeaderAuth();
        F.showAlert(alertBox, 'success', 'Профиль сохранён.', true);
        F.toast('Изменения профиля сохранены.');
      } catch (error) {
        if (error.status === 401) {
          window.location.assign(F.loginUrl('/account'));
          return;
        }
        F.showAlert(alertBox, 'error', error.message || 'Не удалось сохранить профиль.', true);
      } finally {
        F.setBusy(button, false);
      }
    });
  }

  function bindLogout() {
    const button = document.getElementById('logout-btn');
    if (!button) return;
    button.addEventListener('click', async () => {
      const alertBox = document.getElementById('account-alert');
      F.clearAlert(alertBox);
      F.setBusy(button, true);
      try {
        await F.api('/api/auth/logout', { method: 'POST', csrf: true });
      } catch (error) {
        if (error.status !== 401) {
          F.setBusy(button, false);
          F.showAlert(alertBox, 'error', error.message || 'Не удалось выйти из аккаунта.', true);
          return;
        }
      }
      F.state.user = null;
      F.state.csrfToken = null;
      F.state.subscription = null;
      window.location.assign('/login');
    });
  }

  async function start() {
    await F.init();
    const loading = document.getElementById('account-loading');
    const gate = document.getElementById('account-gate');
    const app = document.getElementById('account-app');
    if (loading) loading.hidden = true;

    if (!F.state.user) {
      const login = document.getElementById('gate-login');
      const register = document.getElementById('gate-register');
      if (login) login.href = F.loginUrl('/account');
      if (register) register.href = `${F.loginUrl('/account')}#register`;
      if (gate) gate.hidden = false;
      return;
    }

    if (app) app.hidden = false;
    renderProfile();
    renderSubscription();
    renderPayments();
    bindProfileForm();
    bindLogout();
    await handlePaymentReturn();
  }

  F.init().then(start);
})();
