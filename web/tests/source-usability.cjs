// Run from the repo root with Playwright available on NODE_PATH.
const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require('playwright');

const lab = { id: 'remote-lab', name: 'LAB-PC', kind: 'remote', remote_kind: 'sm', url: 'http://192.168.250.10:8086', online: true };

async function run() {
  const { createServer } = await import('vite');
  const server = await createServer({
    root: path.resolve(__dirname, '..'), configFile: false,
    esbuild: { jsx: 'automatic' }, server: { host: '127.0.0.1', port: 0 },
    plugins: [{
      name: 'source-fixture',
      resolveId: id => id === '/source-fixture.js' ? id : undefined,
      load: id => id === '/source-fixture.js' ? `
        import React, { useSyncExternalStore } from 'react';
        import { createRoot } from 'react-dom/client';
        import '/src/styles.css';
        import { Topbar } from '/src/components/Topbar.tsx';
        import { store } from '/src/store.ts';
        function Dashboard() {
          useSyncExternalStore(store.subscribe, store.getVersion);
          return React.createElement(Topbar, {
            title: 'Основная', editable: true, editing: false,
            onAdd: type => { document.body.dataset.addedTile = type; },
            onOpenSource: id => store.setActiveTab(id),
          });
        }
        await store.bootstrap();
        createRoot(document.getElementById('root')).render(React.createElement(Dashboard));` : undefined,
    }],
  });
  await server.listen();
  let browser;
  try {
    browser = await chromium.launch({ channel: 'chrome' });
    for (const width of [1366, 390]) {
      const page = await browser.newPage({ viewport: { width, height: 800 }, isMobile: width < 500, hasTouch: width < 500 });
      page.setDefaultTimeout(4500);
      const errors = [];
      page.on('pageerror', error => errors.push(error.message));
      let added = false;
      let checks = 0;
      let removals = 0;
      const ports = { address: '192.168.250.1', wan_mbps: 1000, public_key: null };
      const integrations = { proxmox: { address: 'https://192.168.250.100:8006', configured: true }, openwrt: ports };
      await page.route(server.resolvedUrls.local[0], route => route.fulfill({
        contentType: 'text/html',
        body: '<meta name="viewport" content="width=device-width, initial-scale=1"><div id="root"></div><script type="module" src="/source-fixture.js"></script>',
      }));
      await page.route('**/api/**', async route => {
        const request = route.request();
        const endpoint = new URL(request.url()).pathname;
        const reply = (json, status = 200) => route.fulfill({ json, status });
        if (endpoint === '/api/config') return reply({
          platform: 'linux', collector: { source: 'mock' }, dashboard: { tab_sort: 'name' },
          tabs: [
            { id: 'local', name: 'Локальный', kind: 'local', online: true },
            { id: 'infra-proxmox', name: 'Proxmox', kind: 'infrastructure', online: true },
            { id: 'infra-router', name: 'OpenWrt', url: 'http://' + ports.address, kind: 'infrastructure', online: true },
            ...Array.from({ length: 6 }, (_, i) => ({ id: `remote-${i}`, name: `Сервер ${i}`, kind: 'remote' })),
            ...(added ? [lab] : []),
          ],
        });
        if (endpoint === '/api/central') {
          const sample = { host: lab.name, ip: '192.168.250.10', started_at: 1760000000, value: 95, threshold: 80 };
          const incidents = [
            { ...sample, id: 1, title: 'Высокая нагрузка CPU', metric: 'cpu.load' },
            { ...sample, id: 2, title: 'IP используется дважды', metric: 'ip.duplicate' },
            { ...sample, id: 3, title: 'Нагрузка LAN', host: 'OpenWrt', ip: ports.address, metric: 'net.lan1.rx' },
          ];
          return reply({ enabled: true, settings: { retention_days: 30 }, active: incidents, history: incidents,
            router: { ports: [] } });
        }
        if (endpoint === '/api/central/integrations') return reply(integrations);
        if (endpoint === '/api/remotes/scan') return reply({
          ok: true, scanned: 1, ranges: [],
          found: [{ machine: lab.name, url: lab.url, host: '192.168.250.10', port: 8086, auth_required: true }],
        });
        if (endpoint === '/api/central/integrations/openwrt') {
          const { wan_mbps, save } = request.postDataJSON();
          if (wan_mbps === 1) return reply({ error: 'Проверь скорость WAN.' }, 400);
          assert.equal(wan_mbps, 1000);
          return reply({ message: save ? 'OpenWrt подключён.' : 'Проверка успешна. Получены данные 4 портов.' });
        }
        if (endpoint === '/api/remotes/test') {
          const { url } = request.postDataJSON();
          assert.equal(url, lab.url);
          checks++;
          return reply(checks === 1 ? { ok: false, detail: 'Сервер не ответил' } : { ok: true, detail: 'SM-server' });
        }
        if (endpoint === '/api/remotes') {
          assert.equal(request.method(), 'POST');
          const { name, url } = request.postDataJSON();
          assert.equal(name, lab.name);
          assert.equal(url, lab.url);
          added = true;
          return reply({ id: lab.id });
        }
        if (endpoint === '/api/remotes/remote-lab') {
          assert.equal(request.method(), 'DELETE');
          removals++;
          if (removals === 1) return reply({ error: 'Тестовый сбой' }, 500);
          added = false;
          return reply({ ok: true });
        }
        return reply({}, 404);
      });

      await page.goto(server.resolvedUrls.local[0]);
      const add = page.getByRole('button', { name: 'Добавить источник', exact: true });
      const tile = page.getByRole('button', { name: '+ Плитка', exact: true });
      assert.match(await add.innerText(), /Источник/);
      assert.ok(await tile.isVisible());
      await tile.click();
      const catalog = page.locator('.add-popup');
      await catalog.getByRole('button').first().waitFor();
      assert.equal(await page.getByRole('dialog').count(), 0);
      await catalog.getByRole('button').first().click();
      assert.ok(await page.locator('body').getAttribute('data-added-tile'));
      await add.click();
      const dialog = page.getByRole('dialog');
      await dialog.getByRole('button', { name: /^OpenWrt/ }).waitFor();
      if (process.env.SM_UX_SCREENSHOTS) await dialog.screenshot({ path: path.join(process.env.SM_UX_SCREENSHOTS, `chooser-${width}.png`) });
      await dialog.getByRole('button', { name: /^Компьютер/ }).click();
      const check = dialog.getByRole('button', { name: 'Проверить связь' });
      assert.ok(await check.isDisabled());
      await dialog.getByRole('button', { name: 'Назад' }).click();
      await dialog.getByRole('button', { name: /^OpenWrt/ }).click();
      const wan = dialog.getByLabel(/Скорость WAN/);
      await wan.fill('1000.5');
      assert.ok(await check.isDisabled());
      await wan.fill('1');
      await check.click();
      await dialog.getByRole('alert').getByText('Проверь скорость WAN.').waitFor();
      assert.equal(await wan.inputValue(), '1');
      await wan.fill('1000');
      await check.click();
      await dialog.getByRole('status').getByText(/Получены данные 4 портов/).waitFor();
      await dialog.getByRole('button', { name: 'Сохранить' }).click();
      await dialog.getByRole('status').getByText('OpenWrt подключён.').waitFor();
      await dialog.getByRole('button', { name: 'Готово' }).click();

      await add.click();
      await dialog.getByRole('button', { name: /^Компьютер/ }).click();
      await dialog.getByRole('button', { name: 'Найти в сети', exact: true }).click();
      await dialog.getByRole('button', { name: 'Выбрать', exact: true }).click();
      assert.equal(await dialog.getByLabel('Имя', { exact: true }).inputValue(), lab.name);
      assert.equal(await dialog.getByLabel('IP / хост', { exact: true }).inputValue(), '192.168.250.10');
      await dialog.getByLabel(/Ключ \(нужен/).fill('test-only-key');
      await check.click();
      await dialog.getByRole('alert').getByText(/Сервер не ответил/).waitFor();
      await check.click();
      await dialog.getByRole('status').getByText('доступно: SM-server', { exact: true }).waitFor();
      await dialog.getByRole('button', { name: 'Добавить', exact: true }).click();
      const sources = page.getByLabel('Источник', { exact: true });
      await sources.locator('option', { hasText: lab.name }).waitFor({ state: 'attached' });
      assert.equal(await sources.inputValue(), lab.id);
      await sources.selectOption('local');
      const alerts = page.getByRole('button', { name: /^Алерты/ });
      await alerts.click();
      await dialog.getByRole('button', { name: 'Показать порты роутера' }).click();
      await dialog.getByText(/Физические порты OpenWrt/).waitFor();
      await dialog.getByRole('button', { name: /^Активные/ }).click();
      assert.equal(await dialog.getByRole('button', { name: 'Открыть источник', exact: true }).count(), 1);
      await dialog.getByRole('button', { name: 'Открыть источник', exact: true }).click();
      assert.equal(await sources.inputValue(), lab.id);
      await page.getByRole('button', { name: 'Настройки источника' }).click();
      const remove = dialog.getByRole('button', { name: 'Убрать из мониторинга' });
      page.once('dialog', prompt => prompt.dismiss());
      await remove.click();
      assert.equal(removals, 0);
      page.once('dialog', prompt => prompt.accept());
      await remove.click();
      await dialog.getByRole('alert').getByText(/Не удалось убрать/).waitFor();
      page.once('dialog', prompt => prompt.accept());
      await remove.click();
      await dialog.waitFor({ state: 'hidden' });
      assert.equal(await sources.inputValue(), 'local');
      assert.equal(await sources.locator('option', { hasText: lab.name }).count(), 0);

      await sources.selectOption('infra-proxmox');
      await page.getByRole('button', { name: 'Настройки источника' }).click();
      await dialog.getByRole('heading', { name: 'Подключение Proxmox' }).waitFor();
      await page.keyboard.press('Escape');
      await dialog.waitFor({ state: 'hidden' });
      assert.deepEqual(errors, []);
      console.log(`${width}px: источник и плитка, возврат, поиск в сети, повтор после ошибки, алерт → источник или порты, добавление и удаление`);
      if (process.env.SM_UX_SCREENSHOTS) await page.screenshot({ path: path.join(process.env.SM_UX_SCREENSHOTS, `sources-${width}.png`) });
      await page.close();
    }
  } finally {
    await browser?.close();
    await server.close();
  }
}

run().catch(error => { console.error(error); process.exitCode = 1; });
