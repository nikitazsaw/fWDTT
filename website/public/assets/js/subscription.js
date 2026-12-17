'use strict';

(function () {
  const F = window.Fwdtt;

  function isSafeConfirmationUrl(value) {
    if (typeof value !== 'string' || !value) return false;
    try {
      const url = new URL(value);
      if (url.protocol !== 'https:') return false;
      const host = url.hostname.toLowerCase();
      return host === 'yoomoney.ru' || host.endsWith('.yoomoney.ru') ||
        host === 'yookassa.ru' || host.endsWith('.yookassa.ru') ||
        host === 'yookassa.com' || host.endsWith('.yookassa.com');
    } catch {
      return false;
    }
  }

  function applyPlan(plan) {
    if (!plan) return;
    const priceEl = document.getElementById('plan-price-value');
    const daysEl = document.getElementById('plan-days');
    if (priceEl && Number.isFinite(Number(plan.priceRub))) priceEl.textContent = F.formatNumber(plan.priceRub);
    if (daysEl && Number.isFinite(Number(plan.days))) daysEl.textContent = String(plan.days);
  }

  function linkButton(className, label, href) {
    const link = F.el('a', className, label);
    link.href = href;
    return link;
  }

  function renderSignedOut(root) {
    root.replaceChildren();
    const head = F.el('div', 'card-head');
    const titles = F.el('div');
    titles.appendChild(F.el('h2', '', 'Войдите в аккаунт'));
    titles.appendChild(F.el('p', '', 'Чтобы оформить или продлить FWDTT Premium, нужен аккаунт на сайте.'));
    head.appendChild(titles);
    root.appendChild(head);

    const list = F.el('ul', 'check-list success');
    const items = [
      'Подписка и история платежей привязаны к вашему email',
      'После оплаты конфигурации появятся в личном кабинете',
      'Регистрация занимает меньше минуты'
    ];
    for (const text of items) {
      const li = F.el('li');
      const icon = F.el('span');
      icon.innerHTML = F.icons.check;
      li.appendChild(icon);
      li.appendChild(F.el('span', '', text));
      list.appendChild(li);
    }
    root.appendChild(list);

    const actions = F.el('div', 'form-actions');
    actions.appendChild(linkButton('btn btn-primary', 'Войти', F.loginUrl('/subscription')));
    const register = linkButton('btn btn-outline', 'Создать аккаунт', `${F.loginUrl('/subscription')}#register`);
    actions.appendChild(register);
    root.appendChild(actions);
  }

  function renderPaymentWarning(root, paymentsEnabled, active) {
    if (paymentsEnabled) return;
    const alert = F.el('div', 'alert alert-warning');
    const content = F.el('div');
    const strong = F.el('strong', '', 'Приём платежей пока не подключён. ');
    content.appendChild(strong);
    content.appendChild(document.createTextNode(
      active
        ? 'Продлить подписку сейчас нельзя: администратор ещё не настроил ЮKassa. Действующая подписка продолжает работать до указанной даты.'
        : 'Администратор ещё не настроил ключи ЮKassa, поэтому кнопка оплаты неактивна. Деньги не списываются.'
    ));
    F.showAlert(alert, 'warning', content);
    root.appendChild(alert);
  }

  function renderLoggedIn(root, state) {
    root.replaceChildren();
    const sub = state.subscription;
    const active = Boolean(sub && sub.status === 'active' && sub.active);
    const paymentsEnabled = Boolean(state.paymentsEnabled);
    const plan = state.plan || (state.config && state.config.plan) || { priceRub: 250, days: 30, id: 'premium', name: 'FWDTT Premium' };

    const head = F.el('div', 'card-head');
    const titles = F.el('div');
    titles.appendChild(F.el('h2', '', 'Ваша подписка'));
    titles.appendChild(F.el('p', '', plan.name || 'FWDTT Premium'));
    head.appendChild(titles);
    const status = F.subscriptionStatus(active ? 'active' : (sub ? sub.status : 'inactive'));
    head.appendChild(F.createBadge(status.label, status.cls));
    root.appendChild(head);

    const expiry = F.el('div', 'sub-expiry', active && sub ? F.formatDate(sub.expiresAt) : 'Нет активной подписки');
    root.appendChild(expiry);
    const hintText = active
      ? `Подписка активна до ${F.formatDateTime(sub.expiresAt)}. Продление добавит ещё ${plan.days} дней к текущему сроку.`
      : `Оформите подписку, чтобы получить персональную ссылку и конфигурации. Срок действия — ${plan.days} дней с момента подтверждения оплаты.`;
    root.appendChild(F.el('p', 'text-muted text-small', hintText));

    if (active && sub) {
      const kv = F.el('dl', 'kv');
      const urlRow = F.el('div', 'kv-row');
      urlRow.appendChild(F.el('dt', '', 'Ссылка подписки'));
      const dd = F.el('dd', '', sub.url || '—');
      urlRow.appendChild(dd);
      kv.appendChild(urlRow);
      root.appendChild(kv);
      const actions = F.el('div', 'form-actions');
      const configs = linkButton('btn btn-secondary', 'Открыть конфигурации', '/configs');
      actions.appendChild(configs);
      root.appendChild(actions);
    }

    renderPaymentWarning(root, paymentsEnabled, active);

    const payButton = F.el('button', 'btn btn-primary btn-lg btn-block');
    payButton.type = 'button';
    payButton.id = 'pay-button';
    payButton.textContent = active
      ? `Продлить на ${plan.days} дней — ${F.formatRub(plan.priceKopecks)}`
      : `Оплатить ${F.formatRub(plan.priceKopecks)}`;
    if (!paymentsEnabled) {
      payButton.disabled = true;
      payButton.textContent = active ? 'Продление пока недоступно' : 'Оплата пока недоступна';
    }
    const payWrap = F.el('div');
    payWrap.classList.add('pay-wrap');
    payWrap.appendChild(payButton);
    const payNote = F.el('p', 'field-hint', paymentsEnabled
      ? 'Нажимая кнопку, вы перейдёте на защищённую страницу оплаты ЮKassa. Автосписаний нет.'
      : 'Онлайн-оплата станет доступна после подключения платёжного провайдера. Сейчас деньги не списываются.');
    payWrap.appendChild(payNote);
    root.appendChild(payWrap);

    if (paymentsEnabled) {
      payButton.addEventListener('click', async () => {
        const alertBox = document.getElementById('pay-alert');
        F.clearAlert(alertBox);
        F.setBusy(payButton, true);
        try {
          const result = await F.api('/api/payments', {
            method: 'POST',
            csrf: true,
            body: { planId: plan.id || 'premium' }
          });
          const payment = result && result.payment;
          if (!payment) throw new F.ApiError(500, 'invalid_response', 'Сервер не вернул данные платежа.');
          if (payment.status === 'succeeded') {
            F.toast('Платёж уже подтверждён. Подписка обновлена.');
            const me = await F.api('/api/me');
            F.applyMe(me);
            renderLoggedIn(root, F.state);
            return;
          }
          if (payment.confirmationUrl) {
            if (!isSafeConfirmationUrl(payment.confirmationUrl)) {
              throw new F.ApiError(502, 'unsafe_redirect', 'Платёжный провайдер вернул недопустимую ссылку на оплату.');
            }
            window.location.assign(payment.confirmationUrl);
            return;
          }
          F.showAlert(alertBox, 'info', 'Платёж создан, но ссылка на оплату пока не получена. Откройте личный кабинет, чтобы проверить статус.');
          F.setBusy(payButton, false);
        } catch (error) {
          F.setBusy(payButton, false);
          if (error.code === 'payments_not_configured') {
            F.state.paymentsEnabled = false;
            renderLoggedIn(root, F.state);
            F.showAlert(alertBox, 'warning', error.message, true);
            return;
          }
          if (error.status === 401) {
            const content = F.el('div');
            content.appendChild(document.createTextNode(`${error.message} `));
            const link = F.el('a', 'text-link', 'Войти заново');
            link.href = F.loginUrl('/subscription');
            content.appendChild(link);
            F.showAlert(alertBox, 'error', content, true);
            return;
          }
          F.showAlert(alertBox, 'error', error.message || 'Не удалось создать платёж. Попробуйте ещё раз.', true);
        }
      });
    }
  }

  function renderError(root, error) {
    root.replaceChildren();
    const alert = F.el('div', 'alert alert-error');
    F.showAlert(alert, 'error', error && error.message ? error.message : 'Не удалось загрузить данные подписки.');
    root.appendChild(alert);
    const actions = F.el('div', 'form-actions');
    const retry = F.el('button', 'btn btn-secondary btn-sm', 'Обновить страницу');
    retry.type = 'button';
    retry.addEventListener('click', () => window.location.reload());
    actions.appendChild(retry);
    root.appendChild(actions);
  }

  async function start() {
    const root = document.getElementById('sub-state');
    if (!root) return;
    await F.init();
    const state = F.state;
    applyPlan(state.plan || (state.config && state.config.plan));
    if (!state.user) {
      renderSignedOut(root);
      return;
    }
    renderLoggedIn(root, state);
  }

  F.init().then(start);
})();
