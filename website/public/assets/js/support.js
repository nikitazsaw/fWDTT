'use strict';

(function () {
  const F = window.Fwdtt;

  function validEmail(value) {
    return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(String(value || '').trim());
  }

  function safeTelegramUrl(value) {
    if (typeof value !== 'string' || !value.trim()) return '';
    try {
      const url = new URL(value.trim());
      if (url.protocol !== 'https:') return '';
      const host = url.hostname.toLowerCase();
      if (!['t.me', 'telegram.me', 'telegram.dog'].includes(host)) return '';
      if (url.pathname.replace(/\/+$/, '') === '') return '';
      return url.toString();
    } catch {
      return '';
    }
  }

  function setupTelegram() {
    const link = document.getElementById('telegram-link');
    const note = document.getElementById('telegram-note');
    if (!link) return;
    const config = F.state.config || {};
    const url = safeTelegramUrl(config.supportTelegramUrl);
    if (!url) {
      link.hidden = true;
      return;
    }
    link.href = url;
    link.hidden = false;
    if (note) note.textContent = 'Если удобнее переписываться в Telegram, откройте ссылку поддержки. Для вопросов по аккаунту и платежам всё равно можно использовать форму слева.';
  }

  function setupForm() {
    const form = document.getElementById('support-form');
    const alertBox = document.getElementById('support-alert');
    if (!form) return;
    const nameInput = document.getElementById('support-name');
    const emailInput = document.getElementById('support-email');
    const subjectInput = document.getElementById('support-subject');
    const messageInput = document.getElementById('support-message');
    const counter = document.getElementById('support-message-count');
    const submit = document.getElementById('support-submit');

    const user = F.state.user;
    if (user) {
      if (nameInput && !nameInput.value) nameInput.value = user.name || '';
      if (emailInput && !emailInput.value) emailInput.value = user.email || '';
    }

    function updateCounter() {
      if (counter && messageInput) counter.textContent = `${messageInput.value.length} / 5000`;
    }
    if (messageInput) messageInput.addEventListener('input', updateCounter);
    updateCounter();

    form.addEventListener('submit', async (event) => {
      event.preventDefault();
      F.clearAlert(alertBox);
      const name = String(nameInput.value).trim();
      const email = String(emailInput.value).trim();
      const subject = String(subjectInput.value).trim();
      const message = String(messageInput.value).trim();

      if (name.length < 2) {
        F.showAlert(alertBox, 'error', 'Укажите имя (не менее 2 символов).');
        nameInput.focus();
        return;
      }
      if (!validEmail(email)) {
        F.showAlert(alertBox, 'error', 'Укажите корректный email для ответа.');
        emailInput.focus();
        return;
      }
      if (subject.length < 3) {
        F.showAlert(alertBox, 'error', 'Укажите тему обращения (не менее 3 символов).');
        subjectInput.focus();
        return;
      }
      if (message.length < 10) {
        F.showAlert(alertBox, 'error', 'Опишите вопрос подробнее (не менее 10 символов).');
        messageInput.focus();
        return;
      }

      F.setBusy(submit, true);
      try {
        const result = await F.api('/api/support', {
          method: 'POST',
          body: { name, email, subject, message }
        });
        const ticket = result && result.ticketId ? ` №${result.ticketId}` : '';
        F.showAlert(alertBox, 'success', `Обращение${ticket} принято. Ответ отправим на ${email}.`, true);
        F.toast('Обращение отправлено.');
        if (subjectInput) subjectInput.value = '';
        if (messageInput) {
          messageInput.value = '';
          updateCounter();
        }
        subjectInput.focus();
      } catch (error) {
        if (error.status === 429) {
          F.showAlert(alertBox, 'warning', error.message || 'Слишком много обращений. Попробуйте позже.', true);
        } else {
          F.showAlert(alertBox, 'error', error.message || 'Не удалось отправить обращение. Попробуйте ещё раз.', true);
        }
      } finally {
        F.setBusy(submit, false);
      }
    });
  }

  async function start() {
    await F.init();
    setupTelegram();
    setupForm();
  }

  F.init().then(start);
})();
