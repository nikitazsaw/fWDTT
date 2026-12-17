'use strict';

(function () {
  const F = window.Fwdtt;

  function subIsActive(sub) {
    return Boolean(sub && sub.status === 'active' && sub.active);
  }

  function copyButton(label, getValue) {
    const button = F.el('button', 'btn btn-secondary btn-sm');
    button.type = 'button';
    button.appendChild(F.iconNode('copy'));
    button.appendChild(document.createTextNode(label));
    button.addEventListener('click', async () => {
      const value = getValue();
      if (!value) return;
      const ok = await F.copyText(value);
      F.toast(ok ? 'Скопировано в буфер обмена.' : 'Не удалось скопировать. Выделите текст вручную.', ok ? 'success' : 'error');
    });
    return button;
  }

  function copyRow(value) {
    const row = F.el('div', 'copy-row');
    const box = F.el('code', 'code-box', value);
    row.appendChild(box);
    row.appendChild(copyButton('Копировать', () => value));
    return row;
  }

  function renderInactive(panel, sub) {
    panel.replaceChildren();
    const card = F.el('div', 'card card-elevated');
    const head = F.el('div', 'card-head');
    const titles = F.el('div');
    titles.appendChild(F.el('h2', '', 'Подписка не активна'));
    titles.appendChild(F.el('p', '', 'Конфигурации доступны только при активной подписке FWDTT Premium.'));
    head.appendChild(titles);
    const status = F.subscriptionStatus(sub ? sub.status : 'inactive');
    head.appendChild(F.createBadge(status.label, status.cls));
    card.appendChild(head);

    const text = F.el('p', 'text-muted');
    text.textContent = sub && sub.status === 'expired'
      ? `Срок подписки истёк ${F.formatDate(sub.expiresAt)}. Продлите подписку, чтобы снова получить доступ к конфигурациям.`
      : 'Оформите подписку FWDTT Premium — после подтверждения оплаты персональная ссылка и конфигурации появятся на этой странице.';
    card.appendChild(text);

    const actions = F.el('div', 'form-actions');
    const link = F.el('a', 'btn btn-primary', 'Перейти к подписке');
    link.href = '/subscription';
    actions.appendChild(link);
    if (sub && sub.status === 'expired') {
      const history = F.el('a', 'btn btn-secondary', 'История платежей');
      history.href = '/account';
      actions.appendChild(history);
    }
    card.appendChild(actions);
    panel.replaceChildren(card);
  }

  function renderSubscriptionPanel(panel, state, reload) {
    const sub = state.subscription;
    const card = F.el('div', 'card card-elevated');
    const head = F.el('div', 'card-head');
    const titles = F.el('div');
    titles.appendChild(F.el('h2', '', 'Персональная ссылка подписки'));
    titles.appendChild(F.el('p', '', 'Действует, пока подписка активна'));
    head.appendChild(titles);
    head.appendChild(F.createBadge('Активна', 'success'));
    card.appendChild(head);

    const url = sub && sub.url ? sub.url : '';
    if (url) {
      card.appendChild(copyRow(url));
    }
    const kv = F.el('dl', 'kv');
    const expiryRow = F.el('div', 'kv-row');
    expiryRow.appendChild(F.el('dt', '', 'Подписка активна до'));
    expiryRow.appendChild(F.el('dd', '', F.formatDateTime(sub.expiresAt)));
    kv.appendChild(expiryRow);
    const tokenRow = F.el('div', 'kv-row');
    tokenRow.appendChild(F.el('dt', '', 'Обновлено'));
    tokenRow.appendChild(F.el('dd', '', F.formatDateTime(sub.updatedAt || sub.startedAt || sub.expiresAt)));
    kv.appendChild(tokenRow);
    card.appendChild(kv);

    const actions = F.el('div', 'form-actions');
    const regenerate = F.el('button', 'btn btn-outline btn-sm', 'Перевыпустить ссылку');
    regenerate.type = 'button';
    regenerate.addEventListener('click', async () => {
      if (!window.confirm('Перевыпустить ссылку подписки? Старая ссылка сразу перестанет работать.')) return;
      const alertBox = document.getElementById('configs-alert');
      F.clearAlert(alertBox);
      F.setBusy(regenerate, true);
      try {
        const result = await F.api('/api/subscription/regenerate', { method: 'POST', csrf: true });
        if (result && result.subscription) {
          F.state.subscription = result.subscription;
          F.toast('Новая ссылка подписки создана.');
          reload();
        } else {
          throw new F.ApiError(500, 'invalid_response', 'Сервер не вернул данные подписки.');
        }
      } catch (error) {
        F.setBusy(regenerate, false);
        F.showAlert(alertBox, 'error', error.message || 'Не удалось перевыпустить ссылку.', true);
      }
    });
    actions.appendChild(regenerate);
    card.appendChild(actions);
    panel.replaceChildren(card);
  }

  function renderLinksLoading(panel) {
    panel.replaceChildren();
    const card = F.el('div', 'card');
    const head = F.el('div', 'card-head');
    const titles = F.el('div');
    titles.appendChild(F.el('h2', '', 'Конфигурации'));
    titles.appendChild(F.el('p', '', 'Загружаем список…'));
    head.appendChild(titles);
    card.appendChild(head);
    const line = F.el('div', 'skeleton skeleton-block');
    card.appendChild(line);
    panel.appendChild(card);
  }

  function renderLinks(panel, links, notice, reload) {
    panel.replaceChildren();
    const card = F.el('div', 'card');
    const head = F.el('div', 'card-head');
    const titles = F.el('div');
    titles.appendChild(F.el('h2', '', 'Конфигурации'));
    titles.appendChild(F.el('p', '', links.length > 0 ? `Доступно ссылок: ${links.length}` : 'Готовые ссылки для клиента'));
    head.appendChild(titles);
    card.appendChild(head);

    if (links.length > 0) {
      const list = F.el('div', 'config-list');
      for (const item of links) {
        const row = F.el('div', 'config-item');
        const info = F.el('div', 'config-item-info');
        info.appendChild(F.el('div', 'config-item-name', item.name || 'FWDTT'));
        const url = F.el('div', 'config-item-url', item.link || '');
        info.appendChild(url);
        row.appendChild(info);
        row.appendChild(copyButton('Копировать', () => item.link || ''));
        list.appendChild(row);
      }
      card.appendChild(list);
    } else {
      const alert = F.el('div', 'alert alert-info');
      const content = F.el('div');
      content.appendChild(F.el('strong', '', notice === 'configuration_pending' ? 'Ссылки конфигураций ещё не добавлены. ' : 'Список конфигураций пуст. '));
      content.appendChild(document.createTextNode(
        'Персональная ссылка подписки уже создана и работает. Конфигурации появятся здесь автоматически, как только администратор их добавит.'
      ));
      F.showAlert(alert, 'info', content);
      card.appendChild(alert);
    }

    const actions = F.el('div', 'form-actions');
    const refresh = F.el('button', 'btn btn-ghost btn-sm', 'Обновить список');
    refresh.type = 'button';
    refresh.appendChild(F.iconNode('check'));
    refresh.addEventListener('click', () => reload());
    actions.appendChild(refresh);
    const account = F.el('a', 'btn btn-ghost btn-sm', 'Личный кабинет');
    account.href = '/account';
    actions.appendChild(account);
    card.appendChild(actions);
    panel.replaceChildren(card);
  }

  function renderLinksError(panel, error, reload) {
    panel.replaceChildren();
    const card = F.el('div', 'card');
    const head = F.el('div', 'card-head');
    const titles = F.el('div');
    titles.appendChild(F.el('h2', '', 'Конфигурации'));
    head.appendChild(titles);
    card.appendChild(head);
    const alert = F.el('div', 'alert alert-error');
    F.showAlert(alert, 'error', error.message || 'Не удалось получить список конфигураций.');
    card.appendChild(alert);
    const actions = F.el('div', 'form-actions');
    const refresh = F.el('button', 'btn btn-secondary btn-sm', 'Попробовать снова');
    refresh.type = 'button';
    refresh.addEventListener('click', () => reload());
    actions.appendChild(refresh);
    card.appendChild(actions);
    panel.replaceChildren(card);
  }

  async function start() {
    await F.init();
    const loading = document.getElementById('configs-loading');
    const gate = document.getElementById('configs-gate');
    const app = document.getElementById('configs-app');
    if (loading) loading.hidden = true;

    if (!F.state.user) {
      const login = document.getElementById('gate-login');
      const register = document.getElementById('gate-register');
      if (login) login.href = F.loginUrl('/configs');
      if (register) register.href = `${F.loginUrl('/configs')}#register`;
      gate.hidden = false;
      return;
    }
    app.hidden = false;

    const subPanel = document.getElementById('subscription-panel');
    const linksPanel = document.getElementById('links-panel');
    const alertBox = document.getElementById('configs-alert');

    async function loadLinks() {
      const sub = F.state.subscription;
      if (!subIsActive(sub)) return;
      renderLinksLoading(linksPanel);
      const token = String(sub.token || '');
      if (!/^[A-Za-z0-9_-]{20,128}$/.test(token)) {
        renderLinksError(linksPanel, new Error('Не удалось определить токен подписки. Обновите страницу.'), loadLinks);
        return;
      }
      try {
        const data = await F.api(`/s/${encodeURIComponent(token)}`);
        const links = Array.isArray(data.links) ? data.links : [];
        renderLinks(linksPanel, links, data.notice || '', loadLinks);
      } catch (error) {
        renderLinksError(linksPanel, error, loadLinks);
      }
    }

    function renderAll() {
      F.clearAlert(alertBox);
      const sub = F.state.subscription;
      if (!subIsActive(sub)) {
        renderInactive(subPanel, sub);
        linksPanel.replaceChildren();
        linksPanel.hidden = true;
        return;
      }
      linksPanel.hidden = false;
      renderSubscriptionPanel(subPanel, F.state, () => {
        renderAll();
      });
      loadLinks();
    }

    renderAll();
  }

  F.init().then(start);
})();
