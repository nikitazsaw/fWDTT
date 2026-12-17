'use strict';

class DownloadInfoError extends Error {
  constructor(message, code = 'download_unavailable') {
    super(message);
    this.name = 'DownloadInfoError';
    this.code = code;
  }
}

function createDownloadService(config, { fetchImpl = fetch } = {}) {
  const cacheTtlMs = Number(config.github.cacheTtlMs ?? 5 * 60 * 1000);
  let cached = null;
  let cachedAt = 0;
  let inFlight = null;

  function repoUrl() {
    return `https://github.com/${config.github.repo}`;
  }

  function normalizeRelease(release) {
    const tag = typeof release.tag_name === 'string' ? release.tag_name : '';
    const assets = Array.isArray(release.assets) ? release.assets : [];
    return {
      tag,
      version: tag.replace(/^v/i, ''),
      name: typeof release.name === 'string' && release.name.trim() ? release.name.trim() : tag,
      publishedAt: release.published_at || release.created_at || '',
      url: typeof release.html_url === 'string' ? release.html_url : `${repoUrl()}/releases`,
      body: typeof release.body === 'string' ? release.body.slice(0, 30000) : '',
      prerelease: release.prerelease === true,
      draft: release.draft === true,
      assets: assets.slice(0, 30).map((asset) => ({
        name: String(asset.name || ''),
        size: Number(asset.size) || 0,
        contentType: String(asset.content_type || ''),
        downloadUrl: String(asset.browser_download_url || '')
      })).filter((asset) => asset.name && asset.downloadUrl)
    };
  }

  async function loadRelease() {
    if (!config.github.repo) throw new DownloadInfoError('Официальный репозиторий не настроен.', 'repo_not_configured');
    let response;
    try {
      response = await fetchImpl(`${config.github.apiUrl}/repos/${config.github.repo}/releases/latest`, {
        headers: {
          Accept: 'application/vnd.github+json',
          'User-Agent': 'FWDTT-Website/1.0',
          'X-GitHub-Api-Version': '2022-11-28',
          ...(config.github.token ? { Authorization: `Bearer ${config.github.token}` } : {})
        },
        signal: AbortSignal.timeout(10000)
      });
    } catch (error) {
      const timedOut = error && (error.name === 'TimeoutError' || error.name === 'AbortError');
      throw new DownloadInfoError(
        timedOut ? 'GitHub не ответил вовремя.' : 'Не удалось связаться с GitHub.',
        timedOut ? 'github_timeout' : 'github_unreachable'
      );
    }
    if (response.status === 404) {
      throw new DownloadInfoError('Опубликованных релизов пока нет.', 'no_releases');
    }
    if (!response.ok) {
      throw new DownloadInfoError(`GitHub вернул ошибку HTTP ${response.status}.`, 'github_error');
    }
    let data;
    try {
      data = await response.json();
    } catch {
      throw new DownloadInfoError('GitHub вернул некорректный ответ.', 'github_invalid');
    }
    if (!data || typeof data !== 'object' || typeof data.tag_name !== 'string') {
      throw new DownloadInfoError('В ответе GitHub нет данных о релизе.', 'github_invalid');
    }
    return normalizeRelease(data);
  }

  async function getDownloadInfo() {
    const now = Date.now();
    if (cached && now - cachedAt < cacheTtlMs) return cached;
    if (inFlight) return inFlight;
    inFlight = (async () => {
      try {
        const latest = await loadRelease();
        cached = {
          repository: config.github.repo,
          repoUrl: repoUrl(),
          releasesUrl: `${repoUrl()}/releases`,
          latest,
          fetchedAt: new Date().toISOString()
        };
        cachedAt = Date.now();
        return cached;
      } finally {
        inFlight = null;
      }
    })();
    return inFlight;
  }

  function fallbackInfo(error) {
    return {
      repository: config.github.repo,
      repoUrl: repoUrl(),
      releasesUrl: `${repoUrl()}/releases`,
      latest: null,
      error: { code: error.code || 'download_unavailable', message: error.message }
    };
  }

  return { getDownloadInfo, fallbackInfo, repoUrl };
}

module.exports = { createDownloadService, DownloadInfoError };
