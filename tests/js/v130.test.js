'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const { load } = require('./helpers');
test('v1.30 homeHistory drops non-string entries from a corrupt history', async () => {
  const r = await load({ path: '/', body: '<ytm-app></ytm-app>',
    before: (w) => w.localStorage.setItem('ytl_home_hist', JSON.stringify([['a', null, 5, {}, 'b'], 'x'])) });
  assert.equal(JSON.stringify(r.w.ytl._.homeHistory()), '[["a","b"]]');
});
