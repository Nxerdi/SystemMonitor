// Run from the repo root with Playwright available on NODE_PATH: node web/tests/gpu-vf-pointer.cjs
const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require('playwright');

async function run() {
  const { createServer } = await import('vite');
  const server = await createServer({
    root: path.resolve(__dirname, '..'), configFile: false,
    esbuild: { jsx: 'automatic' }, server: { host: '127.0.0.1', port: 0 },
    plugins: [{
      name: 'vf-fixture',
      resolveId: id => id === '/vf-fixture.js' ? id : undefined,
      load: id => id === '/vf-fixture.js' ? `
        import React from 'react';
        import { createRoot } from 'react-dom/client';
        import '/src/styles.css';
        import { GpuControl } from '/src/components/GpuControl.tsx';
        import { FleetView } from '/src/components/FleetView.tsx';
        const root = createRoot(document.getElementById('root'));
        if (location.search) root.render(React.createElement(FleetView, { onOpen: id => document.body.dataset.tab = id }));
        else root.render(React.createElement(GpuControl, {
          onClose: () => document.body.setAttribute('data-closed', '1')
        }));` : undefined,
    }],
  });
  await server.listen();
  let browser;
  try {
    const url = server.resolvedUrls.local[0];
    browser = await chromium.launch({ channel: 'chrome', headless: true });
    const page = await browser.newPage({ viewport: { width: 1400, height: 900 } });
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    await page.route(candidate => candidate.origin === new URL(url).origin && candidate.pathname === '/', route => route.fulfill({ contentType: 'text/html', body:
      '<div id="root"></div><script type="module" src="/vf-fixture.js"></script>' }));
    const current = { power_watts: null, core_offset_mhz: null, memory_offset_mhz: null,
      fan_mode: 'unavailable', fan_percent: 0, fan_curve: [], temperature_limit: 79 };
    const points = Array.from({ length: 12 }, (_, index) => ({
      index, voltage_uv: 500000 + index * 50000, frequency_khz: 1000000 + index * 60000, offset_khz: 0,
    }));
    await page.route('**/api/gpu-control', route => {
      assert.equal(route.request().postDataJSON().command.operation, 'state');
      return route.fulfill({ json: { ok: true, elevated: true, profiles: [], active: {}, autostart: {},
        events: [], recovery: [], devices: [{ id: 'mock-gpu', name: 'Fixture GPU', temperature: 45,
          current, vf_curve: { points }, fans: [] }] } });
    });
    await page.goto(url);
    await page.getByRole('button', { name: 'Редактировать V/F', exact: true }).click({ timeout: 10000 })
      .catch(error => { throw new Error(errors.join('\n') || error.message); });
    const chart = page.locator('svg.gpu-vf-chart');
    await chart.scrollIntoViewIfNeeded();
    const point = chart.locator('[data-vf-point="6"]');
    await page.getByRole('combobox', { name: 'Точка напряжения V/F' }).selectOption('6');
    const input = page.getByRole('spinbutton', { name: 'Частота точки V/F' });
    const initial = await input.inputValue();
    await chart.evaluate(el => {
      window.vfEvents = [];
      for (const type of ['pointerdown', 'pointermove', 'pointerup', 'lostpointercapture']) {
        el.addEventListener(type, e => window.vfEvents.push([type, e.pointerId, e.buttons, e.isPrimary, e.target.getAttribute('data-vf-point')]));
      }
    });
    const start = async () => {
      await point.scrollIntoViewIfNeeded();
      const box = await point.boundingBox();
      const x = box.x + box.width / 2, y = box.y + box.height / 2;
      assert.equal(await page.evaluate(({ x, y }) => document.elementFromPoint(x, y)?.getAttribute('data-vf-point'), { x, y }), '6');
      await page.mouse.move(x, y); await page.mouse.down();
      await page.mouse.move(x, y - 25, { steps: 3 });
      await page.waitForFunction(value => document.querySelector('[aria-label="Частота точки V/F"]').value !== value, initial, { timeout: 3000 })
        .catch(async error => { throw new Error(JSON.stringify(await page.evaluate(() => window.vfEvents)) + errors.join('\n'), { cause: error }); });
    };
    const capture = () => chart.evaluate(el => el.hasPointerCapture(1));
    const box = await chart.boundingBox();
    await page.mouse.move(box.x + 20, box.y + 45); await page.mouse.down();
    await page.mouse.move(box.x + 20, box.y + 60);
    assert.equal(await capture(), false);
    await page.mouse.up();
    assert.equal(await input.inputValue(), initial);
    for (const event of ['Escape', 'blur', 'pointercancel', 'lostpointercapture']) {
      await start();
      assert.notEqual(await input.inputValue(), initial, event);
      if (event === 'Escape') await page.keyboard.press(event);
      else if (event === 'blur') await page.evaluate(() => window.dispatchEvent(new Event('blur')));
      else if (event === 'lostpointercapture') await chart.evaluate(el => el.releasePointerCapture(1));
      else await chart.dispatchEvent(event, { pointerId: 1 });
      await page.mouse.move(box.x + 20, box.y + 45);
      await page.mouse.up();
      assert.equal(await capture(), false, event);
      assert.equal(await input.inputValue(), initial, event);
      assert.equal(await page.locator('body').getAttribute('data-closed'), null, event);
    }
    await start();
    const edited = await input.inputValue();
    await page.mouse.up();
    assert.equal(await capture(), false);
    await page.mouse.move(box.x + 20, box.y + 105);
    assert.equal(await input.inputValue(), edited);
    await page.getByRole('button', { name: 'Отменить шаг', exact: true }).click();
    assert.equal(await input.inputValue(), initial);
    await page.getByRole('button', { name: 'Повторить шаг', exact: true }).click();
    assert.equal(await input.inputValue(), edited);
    await page.getByRole('combobox', { name: 'Масштаб напряжения' }).selectOption('4');
    assert.ok(await chart.locator('[data-vf-point]').count() < points.length);
    assert.deepEqual(errors, []);
    console.log('GPU V/F: pointer capture, cancellation, undo/redo and zoom passed');
    await page.route('**/api/proxmox', route => route.fulfill({ json: {
      configured: true, can_manage: false,
      resources: [
        { id: 'node/pve', type: 'node', node: 'pve', name: 'pve', status: 'online', cpu: .25 },
        { id: 'qemu/101', type: 'qemu', node: 'pve', name: 'Fixture VM', status: 'running', vmid: 101, tab: 'local' },
      ],
    } }));
    await page.route('**/api/proxmox/history?*', route => route.fulfill({ json: [{ cpu: .2 }, { cpu: .25 }] }));
    await page.route('**/api/proxmox/tasks?*', route => route.fulfill({ json: [{ upid: 'test', starttime: 10, type: 'vzdump', id: '101', status: 'OK' }] }));
    await page.route('**/api/mining', route => route.fulfill({ json: {
      configured: true, sources: [{ id: 'srb', tab: 'local', name: 'Fixture miner', online: true, checked_at: 100, gpus: [],
        stats: { uptime: 600, algorithms: [
          { name: 'pearlhash', hashrate: 20e12, average: 19e12, accepted: 41, rejected: 1, stale: null, workers: [] },
          { name: 'randomx', hashrate: 1200, average: 1180, accepted: 2, rejected: 0, stale: null, workers: [] },
        ] } }],
    } }));
    await page.route('**/api/mining/history?*', route => route.fulfill({ json: [{ value: 1000 }, { value: 1200 }] }));
    await page.goto(url + '?fleet');
    await page.getByRole('button', { name: 'Proxmox', exact: true }).click();
    await page.getByRole('combobox', { name: 'Ресурс Proxmox' }).selectOption('qemu/101');
    await page.getByText('Fixture VM · running', { exact: true }).waitFor();
    assert.equal(await page.getByRole('button', { name: 'Штатно выключить', exact: true }).count(), 0);
    await page.getByText(/vzdump 101 · OK/).waitFor();
    await page.getByRole('button', { name: 'Майнинг', exact: true }).click();
    await page.getByText('pearlhash · 20 TH/s', { exact: true }).waitFor();
    await page.getByText('randomx · 1,2 kH/s', { exact: true }).waitFor();
    await page.getByRole('button', { name: 'Профили GPU', exact: true }).click();
    await page.getByRole('heading', { name: 'Управление GPU', exact: true }).waitFor();
    assert.deepEqual(errors, []);
    console.log('Infrastructure: Proxmox inventory, tasks, read-only mode, per-algorithm mining and GPU link passed');
  } finally {
    await browser?.close();
    await server.close();
  }
}

run().catch(error => { console.error(error); process.exitCode = 1; });
