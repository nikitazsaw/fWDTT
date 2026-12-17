'use strict';

(function () {
  const F = window.Fwdtt;

  function setTab(name) {
    const isRegister = name === 'register';
    const tabLogin = document.getElementById('tab-login');
    const tabRegister = document.getElementById('tab-register');
    const panelLogin = document.getElementById('panel-login');
    const panelRegister = document.getElementById('panel-register');
    if (!tabLogin || !tabRegister) return;
    tabLogin.setAttribute('aria-selected', isRegister ? 'false' : 'true');
    tabRegister.setAttribute('aria-selected', isRegister ? 'true' : 'false');
    panelLogin.hidden = isRegister;
    panelRegister.hidden = !isRegister;
    const subtitle = document.getElementById('auth-subtitle');
    if (subtitle) {
      subtitle.textContent = isRegister
        ? 'Создайте аккаунт, чтобы оформить подписку FWDTT Premium и управлять конфигурациями.'
        : 'Войдите, чтобы управлять подпиской и конфигурациями, или создайте новый аккаунт.';
    }
    try {
      const url = new URL(window.location.href);
      if (isRegister) url.hash = 'register';
      else url.hash = '';
      window.history.replaceState(null, '', `${url.pathname}${url.search}${url.hash}`);
    } catch {
      /* ignore */
    }
  }

  function bindPasswordToggles() {
    document.querySelectorAll('[data-password-toggle]').forEach((button) => {
      button.addEventListener('click', () => {
        const input = document.getElementById(button.getAttribute('data-password-toggle'));
        if (!input) return;
        const reveal = input.type === 'password';
        input.type = reveal ? 'text' : 'password';
        button.setAttribute('aria-pressed', reveal ? 'true' : 'false');
        button.setAttribute('aria-label', reveal ? 'Скрыть пароль' : 'Показать пароль');
      });
    });
  }

  function renderLoggedIn() {
    const body = document.getElementById('auth-body');
    if (!body) return;
    const user = F.state.user;
    const next = F.safeNext('/account');
    body.replaceChildren();

    const head = F.el('div', 'card-head');
    const titles = F.el('div');
    titles.appendChild(F.el('h1', 'auth-title', 'Вы уже вошли'));
    titles.appendChild(F.el('p', '', `Аккаунт: ${user.email}`));
    head.appendChild(titles);
    body.appendChild(head);

    const alert = F.el('div', 'alert alert-success');
    F.showAlert(alert, 'success', 'Можно перейти в личный кабинет или продолжить оформление подписки.');
    body.appendChild(alert);

    const actions = F.el('div', 'form-actions');
    const go = F.el('a', 'btn btn-primary', 'Перейти в личный кабинет');
    go.href = next;
    actions.appendChild(go);
    const account = F.el('a', 'btn btn-secondary', 'Аккаунт и подписка');
    account.href = '/account';
    actions.appendChild(account);
    const logout = F.el('button', 'btn btn-ghost', 'Выйти');
    logout.type = 'button';
    logout.addEventListener('click', async () => {
      F.setBusy(logout, true);
      try {
        await F.api('/api/auth/logout', { method: 'POST', csrf: true });
      } catch (error) {
        if (error.status !== 401) {
          F.setBusy(logout, false);
          F.toast(error.message || 'Не удалось выйти.', 'error');
          return;
        }
      }
      window.location.reload();
    });
    actions.appendChild(logout);
    body.appendChild(actions);
  }

  function validateLogin(email, password) {
    if (!email || !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email)) return 'Введите корректный email.';
    if (!password) return 'Введите пароль.';
    return '';
  }

  function validateRegister(name, email, password) {
    if (name.trim().length < 2) return 'Укажите имя (не менее 2 символов).';
    if (!email || !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email)) return 'Введите корректный email.';
    if (password.length < 8) return 'Пароль должен содержать не менее 8 символов.';
    if (password.length > 128) return 'Пароль слишком длинный.';
    if (!/[A-Za-zА-Яа-яЁё]/.test(password) || !/\d/.test(password)) return 'Пароль должен содержать буквы и цифры.';
    return '';
  }

  function collectString(value) {
    return typeof value === 'string' ? value : '';
  }

  function bindForms() {
    const loginForm = document.getElementById('login-form');
    const registerForm = document.getElementById('register-form');
    const loginAlert = document.getElementById('login-alert');
    const registerAlert = document.getElementById('register-alert');

    if (loginForm) {
      loginForm.addEventListener('submit', async (event) => {
        event.preventDefault();
        F.clearAlert(loginAlert);
        const email = collectString(document.getElementById('login-email').value).trim();
        const password = collectString(document.getElementById('login-password').value);
        const problem = validateLogin(email, password);
        if (problem) {
          F.showAlert(loginAlert, 'error', problem);
          return;
        }
        const button = document.getElementById('login-submit');
        F.setBusy(button, true);
        try {
          const result = await F.api('/api/auth/login', { method: 'POST', body: { email, password } });
          F.state.user = result.user;
          F.state.csrfToken = result.csrfToken;
          F.state.subscription = result.subscription;
          window.location.assign(F.safeNext('/account'));
        } catch (error) {
          F.setBusy(button, false);
          F.showAlert(loginAlert, 'error', error.message || 'Не удалось войти.');
        }
      });
    }

    if (registerForm) {
      registerForm.addEventListener('submit', async (event) => {
        event.preventDefault();
        F.clearAlert(registerAlert);
        const name = collectString(document.getElementById('register-name').value).trim();
        const email = collectString(document.getElementById('register-email').value).trim();
        const password = collectString(document.getElementById('register-password').value);
        const problem = validateRegister(name, email, password);
        if (problem) {
          F.showAlert(registerAlert, 'error', problem);
          return;
        }
        const button = document.getElementById('register-submit');
        F.setBusy(button, true);
        try {
          const result = await F.api('/api/auth/register', { method: 'POST', body: { name, email, password } });
          F.state.user = result.user;
          F.state.csrfToken = result.csrfToken;
          F.state.subscription = result.subscription;
          window.location.assign(F.safeNext('/account'));
        } catch (error) {
          F.setBusy(button, false);
          F.showAlert(registerAlert, 'error', error.message || 'Не удалось создать аккаунт.');
        }
      });
    }
  }

  async function start() {
    bindPasswordToggles();
    bindForms();

    document.querySelectorAll('[data-switch-tab]').forEach((link) => {
      link.addEventListener('click', (event) => {
        event.preventDefault();
        setTab(link.getAttribute('data-switch-tab'));
      });
    });
    const tabLogin = document.getElementById('tab-login');
    const tabRegister = document.getElementById('tab-register');
    if (tabLogin) tabLogin.addEventListener('click', () => setTab('login'));
    if (tabRegister) tabRegister.addEventListener('click', () => setTab('register'));

    setTab(window.location.hash === '#register' ? 'register' : 'login');
    await F.init();
    if (F.state.user) renderLoggedIn();
  }

  F.init().then(start);
})();
