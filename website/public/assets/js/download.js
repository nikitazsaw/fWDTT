'use strict';

(function () {
  const F = window.Fwdtt;
  const DEFAULT_REPO = 'https://github.com/nikitazsaw/fWDTT';

  function isSafeDownloadUrl(value) {
    if (typeof value !== 'string') return false;
    try {
      const url = new URL(value);
      return url.protocol === 'https:' && (
        url.hostname === 'github.com' ||
        url.hostname === 'objects.githubusercontent.com' ||
        url.hostname.endsWith('.githubusercontent.com')
      );
    } catch {
      return false;
    }
  }

  function renderError(root, error) {
    const card = F.el('div', 'card card-elevated');
    const head = F.el('div', 'card-head');
    const titleWrap = F.el('div', 'card-title-icon');
    const icon = F.el('div', 'feature-icon');
    icon.appendChild(F.iconNode('alertTriangle'));
    const titles = F.el('div');
    titles.appendChild(F.el('h2', '', 'Не удалось загрузить данные о релизе'));
    titles.appendChild(F.el('p', '', 'GitHub не ответил или релиз ещё не опубликован'));
    titleWrap.appendChild(icon);
    titleWrap.appendChild(titles);
    head.appendChild(titleWrap);
    card.appendChild(head);

    const alert = F.el('div', 'alert alert-warning');
    F.showAlert(alert, 'warning', error && error.message ? error.message : 'Проверьте подключение к интернету и попробуйте обновить страницу.');
    card.appendChild(alert);

    const note = F.el('p', 'text-muted text-small');
    note.textContent = 'Скачать актуальные файлы можно напрямую на GitHub — ссылки всегда доступны, даже если API временно недоступен.';
    note.classList.add('mt-16');
    card.appendChild(note);

    const actions = F.el('div', 'form-actions');
    const repo = F.state.config && F.state.config.repoUrl ? F.state.config.repoUrl : DEFAULT_REPO;
    const releases = F.state.config && F.state.config.releasesUrl ? F.state.config.releasesUrl : `${repo}/releases`;
    const releasesLink = F.el('a', 'btn btn-primary', 'Открыть релизы на GitHub');
    releasesLink.href = releases;
    releasesLink.target = '_blank';
    releasesLink.rel = 'noopener noreferrer';
    const repoLink = F.el('a', 'btn btn-outline', 'Репозиторий');
    repoLink.href = repo;
    repoLink.target = '_blank';
    repoLink.rel = 'noopener noreferrer';
    actions.appendChild(releasesLink);
    actions.appendChild(repoLink);
    card.appendChild(actions);

    root.replaceChildren(card);
  }

  function renderRelease(root, data) {
    const latest = data.latest;
    const repo = data.repoUrl || (F.state.config && F.state.config.repoUrl) || DEFAULT_REPO;
    const releases = data.releasesUrl || `${repo}/releases`;

    const card = F.el('div', 'card card-elevated');
    const head = F.el('div', 'card-head');
    const titles = F.el('div');
    titles.appendChild(F.el('h2', '', `FWDTT ${latest.version || latest.tag || ''}`.trim()));
    titles.appendChild(F.el('p', '', latest.name || 'Последний опубликованный релиз'));
    head.appendChild(titles);
    const badgeKind = latest.prerelease ? 'warning' : 'success';
    head.appendChild(F.createBadge(latest.prerelease ? 'Предрелиз' : 'Последний релиз', badgeKind));
    card.appendChild(head);

    const meta = F.el('div', 'release-meta');
    if (latest.tag) meta.appendChild(F.createBadge(String(latest.tag), 'accent', false));
    const published = F.formatIsoDate(latest.publishedAt);
    if (published !== '—') {
      const publishedText = F.el('span', '', `Опубликовано: ${published}`);
      meta.appendChild(publishedText);
    }
    const releaseLink = F.el('a', 'nav-link-inline', 'Страница релиза');
    releaseLink.href = latest.url && latest.url.startsWith('https://github.com/') ? latest.url : releases;
    releaseLink.target = '_blank';
    releaseLink.rel = 'noopener noreferrer';
    meta.appendChild(releaseLink);
    card.appendChild(meta);

    if (Array.isArray(latest.assets) && latest.assets.length > 0) {
      const list = F.el('div', 'asset-list');
      for (const asset of latest.assets) {
        const item = F.el('div', 'asset-item');
        const icon = F.el('div', 'asset-icon');
        icon.innerHTML = '<svg class="icon" viewBox="0 0 24 24" aria-hidden="true"><path d="M12 3v12"/><path d="m7 10 5 5 5-5"/><path d="M4 20h16"/></svg>';
        item.appendChild(icon);
        const info = F.el('div', 'asset-info');
        info.appendChild(F.el('div', 'asset-name', asset.name));
        const details = [F.formatBytes(asset.size)];
        if (asset.contentType) details.push(asset.contentType);
        info.appendChild(F.el('div', 'asset-meta', details.filter((part) => part && part !== '—').join(' · ')));
        item.appendChild(info);
        if (isSafeDownloadUrl(asset.downloadUrl)) {
          const link = F.el('a', 'btn btn-primary btn-sm', 'Скачать');
          link.href = asset.downloadUrl;
          link.target = '_blank';
          link.rel = 'noopener noreferrer';
          item.appendChild(link);
        } else {
          const disabled = F.el('span', 'badge badge-neutral', 'Ссылка недоступна');
          item.appendChild(disabled);
        }
        list.appendChild(item);
      }
      card.appendChild(list);
    } else {
      const empty = F.el('div', 'alert alert-info');
      F.showAlert(empty, 'info', 'В этом релизе пока нет прикреплённых файлов. Откройте страницу релиза на GitHub, чтобы проверить подробности.');
      card.appendChild(empty);
    }

    if (latest.body) {
      const notes = F.el('div', 'release-notes', latest.body.trim());
      card.appendChild(notes);
    }

    const foot = F.el('div', 'form-actions');
    const allReleases = F.el('a', 'btn btn-secondary btn-sm', 'Все релизы на GitHub');
    allReleases.href = releases;
    allReleases.target = '_blank';
    allReleases.rel = 'noopener noreferrer';
    const repoLink = F.el('a', 'btn btn-ghost btn-sm', 'Исходный код');
    repoLink.href = repo;
    repoLink.target = '_blank';
    repoLink.rel = 'noopener noreferrer';
    foot.appendChild(allReleases);
    foot.appendChild(repoLink);
    card.appendChild(foot);

    root.replaceChildren(card);
  }

  async function initDownload() {
    const root = document.getElementById('release-root');
    if (!root) return;
    await F.init();

    const repo = (F.state.config && F.state.config.repoUrl) || DEFAULT_REPO;
    const releases = (F.state.config && F.state.config.releasesUrl) || `${repo}/releases`;
    const repoLink = document.getElementById('repo-link');
    const releasesLink = document.getElementById('releases-link');
    if (repoLink && repo) repoLink.href = repo;
    if (releasesLink && releases) releasesLink.href = releases;

    try {
      const data = await F.api('/api/download');
      if (data && data.latest) renderRelease(root, data);
      else renderError(root, data && data.error ? data.error : new Error('Релиз пока не опубликован.'));
    } catch (error) {
      renderError(root, error);
    }
  }

  F.init().then(initDownload);
})();
