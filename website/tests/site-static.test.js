'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const PUBLIC = path.resolve(__dirname, '..', 'public');
const PAGES = [
  'index.html',
  'download.html',
  'subscription.html',
  'configs.html',
  'faq.html',
  'support.html',
  'login.html',
  'account.html',
  '404.html'
];
const ROUTES = new Map([
  ['/', 'index.html'],
  ['/download', 'download.html'],
  ['/subscription', 'subscription.html'],
  ['/configs', 'configs.html'],
  ['/faq', 'faq.html'],
  ['/support', 'support.html'],
  ['/login', 'login.html'],
  ['/account', 'account.html']
]);

test('all public pages exist and satisfy the strict CSP markup rules', () => {
  for (const page of PAGES) {
    const file = path.join(PUBLIC, page);
    assert.equal(fs.existsSync(file), true, `${page} must exist`);
    const html = fs.readFileSync(file, 'utf8');
    assert.match(html, /^<!DOCTYPE html>/i, page);
    assert.match(html, /<html lang="ru">/, page);
    assert.match(html, /<meta charset="utf-8">/, page);
    assert.match(html, /<meta name="viewport" content="width=device-width, initial-scale=1">/, page);
    assert.match(html, /<link rel="stylesheet" href="\/assets\/css\/styles\.css">/, page);
    assert.match(html, /<script src="\/assets\/js\/site\.js" defer><\/script>/, page);
    assert.match(html, /<link rel="icon" href="\/assets\/img\/favicon\.svg"/, page);
    assert.doesNotMatch(html, /<style[\s>]/i, `${page} must not contain inline <style>`);
    assert.doesNotMatch(html, /<script(?![^>]*\bsrc=)[^>]*>/i, `${page} must not contain inline scripts`);
    assert.doesNotMatch(html, /<[^>]+\sstyle\s*=/i, `${page} must not contain style attributes`);
    assert.doesNotMatch(html, /<[^>]+\son[a-z]+\s*=/i, `${page} must not contain inline event handlers`);
    assert.doesNotMatch(html, /\sstyle\s*=/, `${page} must not contain style attributes anywhere`);
  }
});

test('internal links, scripts, styles, images and fonts resolve to real files', () => {
  for (const page of PAGES) {
    const html = fs.readFileSync(path.join(PUBLIC, page), 'utf8');
    const attrs = [...html.matchAll(/(?:href|src)="([^"]+)"/g)].map((match) => match[1]);
    for (const raw of attrs) {
      if (raw.startsWith('#') || raw.startsWith('http://') || raw.startsWith('https://') || raw.startsWith('mailto:')) continue;
      assert.ok(raw.startsWith('/'), `${page}: unexpected relative URL ${raw}`);
      const clean = raw.split('#')[0].split('?')[0];
      const mapped = ROUTES.get(clean) || clean.replace(/^\/+/, '');
      const target = path.resolve(PUBLIC, mapped);
      assert.equal(target.startsWith(path.resolve(PUBLIC) + path.sep), true, `${page}: ${raw} escapes public root`);
      assert.equal(fs.existsSync(target), true, `${page}: ${raw} must resolve to ${mapped}`);
    }
  }
});

test('every linked page script and asset exists and uses no inline-only APIs', () => {
  const scriptRefs = new Set();
  for (const page of PAGES) {
    const html = fs.readFileSync(path.join(PUBLIC, page), 'utf8');
    for (const match of html.matchAll(/<script src="([^"]+)" defer><\/script>/g)) {
      scriptRefs.add(match[1]);
    }
  }
  for (const ref of scriptRefs) {
    assert.equal(fs.existsSync(path.resolve(PUBLIC, `.${ref}`)), true, `${ref} must exist`);
  }
  for (const name of ['site.js', 'download.js', 'subscription.js', 'configs.js', 'login.js', 'account.js', 'faq.js', 'support.js']) {
    const file = path.join(PUBLIC, 'assets', 'js', name);
    assert.equal(fs.existsSync(file), true, `${name} must exist`);
    const source = fs.readFileSync(file, 'utf8');
    assert.doesNotThrow(() => new Function(source), `${name} must parse`);
  }
  for (const font of ['inter_regular.ttf', 'inter_medium.ttf', 'inter_semibold.ttf', 'inter_bold.ttf']) {
    const file = path.join(PUBLIC, 'assets', 'fonts', font);
    assert.equal(fs.existsSync(file), true, `${font} must exist`);
    assert.ok(fs.statSync(file).size > 100000, `${font} should be a real font file`);
  }
  const css = fs.readFileSync(path.join(PUBLIC, 'assets', 'css', 'styles.css'), 'utf8');
  assert.match(css, /@font-face/);
  assert.match(css, /inter_regular\.ttf/);
  assert.doesNotMatch(css, /@import\s+url\(/);
});

test('navigation covers all eight pages and required scripts are wired', () => {
  const expectedNav = ['/', '/download', '/subscription', '/configs', '/faq', '/support'];
  for (const page of PAGES) {
    const html = fs.readFileSync(path.join(PUBLIC, page), 'utf8');
    for (const href of expectedNav) {
      assert.match(html, new RegExp(`class="nav-link" href="${href.replace('/', '\\/')}"`), `${page} links ${href}`);
    }
    assert.match(html, /data-auth-slot/, `${page} has auth slot`);
    assert.match(html, /id="year"/, `${page} has year hook`);
  }
  const include = (page, script) => {
    const html = fs.readFileSync(path.join(PUBLIC, page), 'utf8');
    assert.match(html, new RegExp(`<script src="/assets/js/${script.replace('.', '\\.')}" defer></script>`), `${page} loads ${script}`);
  };
  include('download.html', 'download.js');
  include('subscription.html', 'subscription.js');
  include('configs.html', 'configs.js');
  include('faq.html', 'faq.js');
  include('support.html', 'support.js');
  include('login.html', 'login.js');
  include('account.html', 'account.js');
});
