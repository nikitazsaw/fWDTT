'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const { buildConfig } = require('../src/config');
const { createDownloadService, DownloadInfoError } = require('../src/download');

function jsonResponse(status, data) {
  return new Response(JSON.stringify(data), { status, headers: { 'Content-Type': 'application/json' } });
}

function releasePayload() {
  return {
    tag_name: 'v22.0.0',
    name: 'FWDTT 22.0.0',
    published_at: '2026-12-01T10:00:00Z',
    html_url: 'https://github.com/nikitazsaw/fWDTT/releases/tag/v22.0.0',
    body: 'Список изменений',
    prerelease: false,
    draft: false,
    assets: [
      {
        name: 'FWDTT-Setup.exe',
        size: 12345678,
        content_type: 'application/octet-stream',
        browser_download_url: 'https://github.com/nikitazsaw/fWDTT/releases/download/v22.0.0/FWDTT-Setup.exe'
      },
      { name: 'no-url.bin', size: 1, content_type: '', browser_download_url: '' }
    ]
  };
}

test('download service fetches, normalizes and caches the latest release', async () => {
  const config = buildConfig({
    env: {},
    dbPath: ':memory:',
    githubRepo: 'nikitazsaw/fWDTT',
    githubToken: 'ghp_test',
    githubApiUrl: 'https://api.github.test',
    githubCacheTtlMs: 60000
  });
  const calls = [];
  const fetchImpl = async (url, init) => {
    calls.push({ url, init });
    return jsonResponse(200, releasePayload());
  };
  const service = createDownloadService(config, { fetchImpl });
  assert.equal(service.repoUrl(), 'https://github.com/nikitazsaw/fWDTT');

  const first = await service.getDownloadInfo();
  assert.equal(calls.length, 1);
  assert.equal(calls[0].url, 'https://api.github.test/repos/nikitazsaw/fWDTT/releases/latest');
  assert.equal(calls[0].init.headers.Authorization, 'Bearer ghp_test');
  assert.equal(calls[0].init.headers.Accept, 'application/vnd.github+json');
  assert.equal(first.repository, 'nikitazsaw/fWDTT');
  assert.equal(first.repoUrl, 'https://github.com/nikitazsaw/fWDTT');
  assert.equal(first.releasesUrl, 'https://github.com/nikitazsaw/fWDTT/releases');
  assert.ok(first.fetchedAt);
  assert.equal(first.latest.tag, 'v22.0.0');
  assert.equal(first.latest.version, '22.0.0');
  assert.equal(first.latest.name, 'FWDTT 22.0.0');
  assert.equal(first.latest.body, 'Список изменений');
  assert.equal(first.latest.prerelease, false);
  assert.equal(first.latest.assets.length, 1);
  assert.equal(first.latest.assets[0].name, 'FWDTT-Setup.exe');
  assert.equal(first.latest.assets[0].size, 12345678);

  const second = await service.getDownloadInfo();
  assert.equal(calls.length, 1);
  assert.strictEqual(second, first);
});

test('download service deduplicates concurrent requests and handles fallbacks', async () => {
  const baseConfig = buildConfig({
    env: {},
    dbPath: ':memory:',
    githubRepo: 'owner/repo',
    githubApiUrl: 'https://api.github.test',
    githubCacheTtlMs: 0
  });

  let release;
  const gate = new Promise((resolve) => { release = resolve; });
  let calls = 0;
  const slowFetch = async () => {
    calls += 1;
    await gate;
    return jsonResponse(200, releasePayload());
  };
  const service = createDownloadService(baseConfig, { fetchImpl: slowFetch });
  const p1 = service.getDownloadInfo();
  const p2 = service.getDownloadInfo();
  release();
  const [r1, r2] = await Promise.all([p1, p2]);
  assert.equal(calls, 1);
  assert.strictEqual(r1, r2);

  const cases = [
    {
      name: '404',
      fetchImpl: async () => jsonResponse(404, { message: 'Not Found' }),
      code: 'no_releases'
    },
    {
      name: '500',
      fetchImpl: async () => jsonResponse(500, { message: 'boom' }),
      code: 'github_error'
    },
    {
      name: 'bad json',
      fetchImpl: async () => new Response('nope', { status: 200 }),
      code: 'github_invalid'
    },
    {
      name: 'missing tag',
      fetchImpl: async () => jsonResponse(200, { name: 'no tag' }),
      code: 'github_invalid'
    },
    {
      name: 'timeout',
      fetchImpl: async () => {
        const error = new Error('timed out');
        error.name = 'TimeoutError';
        throw error;
      },
      code: 'github_timeout'
    },
    {
      name: 'network',
      fetchImpl: async () => { throw new Error('socket'); },
      code: 'github_unreachable'
    }
  ];

  for (const item of cases) {
    const svc = createDownloadService(baseConfig, { fetchImpl: item.fetchImpl });
    await assert.rejects(() => svc.getDownloadInfo(), (error) => {
      assert.equal(error instanceof DownloadInfoError, true, item.name);
      assert.equal(error.code, item.code, item.name);
      const fallback = svc.fallbackInfo(error);
      assert.equal(fallback.repository, 'owner/repo');
      assert.equal(fallback.repoUrl, 'https://github.com/owner/repo');
      assert.equal(fallback.releasesUrl, 'https://github.com/owner/repo/releases');
      assert.equal(fallback.latest, null);
      assert.equal(fallback.error.code, item.code);
      assert.equal(typeof fallback.error.message, 'string');
      return true;
    });
  }

  const noRepo = buildConfig({ env: {}, dbPath: ':memory:', githubRepo: '' });
  const svc = createDownloadService(noRepo, { fetchImpl: async () => { throw new Error('must not be called'); } });
  await assert.rejects(() => svc.getDownloadInfo(), (error) => error.code === 'repo_not_configured');
});
