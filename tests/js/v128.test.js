'use strict';
// v1.28: bug-fix / de-duplication round (one stylesheet without repeated rules, shared line icon)
const test = require('node:test');
const assert = require('node:assert/strict');
const { load } = require('./helpers');

test('v1.28 stylesheet: no rule body repeated for the same selector list', async () => {
  const { w } = await load({ path: '/' });
  const css = w.document.getElementById('ytl-css').textContent;
  const seen = new Map();
  for (const m of css.matchAll(/([^{}]+)\{([^{}]*)\}/g)) {
    const sel = m[1].trim();
    if (sel.startsWith('@')) continue;
    const key = sel + '{' + m[2];
    assert.ok(!seen.has(key), 'repeated rule: ' + sel.slice(0, 80));
    seen.set(key, 1);
  }
  // the low-motion list for our own controls is written once
  assert.equal(css.split('html[data-ytl-lowmotion] #ytl-sb,').length - 1, 1);
  assert.equal((css.match(/#ytl-chips a\{/g) || []).length, 1, 'one #ytl-chips a block');
});

test('v1.28 one line-icon helper draws the top-bar buttons', async () => {
  const { w } = await load({ path: '/', body: '<ytm-app><ytm-home-logo></ytm-home-logo></ytm-app>' });
  const svg = w.document.querySelector('#ytl-gear svg');
  assert.equal(svg.getAttribute('width'), '24');
  assert.equal(svg.getAttribute('stroke-linecap'), 'round');
  assert.equal(typeof w.ytl._.lineIcon, 'function');
  const small = w.ytl._.lineIcon(['M0 0L1 1'], 20);
  assert.equal(small.getAttribute('width'), '20');
  assert.equal(small.getAttribute('aria-hidden'), 'true');
});
