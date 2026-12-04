import { describe, expect, it } from 'vitest';
import {
  applyFoundToForm, canScan, canSubmitAdd, defaultPort, foundLabel, foundState, parseScanResponse, previewUrl,
  scanPortFrom, scanSummary
} from './remoteUi';
import type { FoundRemote, ScanResponse } from './types';

const found = (over: Partial<FoundRemote> = {}): FoundRemote => ({
  url: 'http://192.168.2.50:8086', host: '192.168.2.50', port: 8086, machine: 'Example-Remote', server: 'SystemMonitor.Server',
  version: '1.1.0', auth_required: false, added: false, ...over
});

const response = (over: Partial<ScanResponse> = {}): ScanResponse => ({
  ok: true, scanned: 254, ranges: ['192.168.2.0/24'], found: [found()], error: null, ...over
});

describe('remoteUi', () => {
  it('SM-server and third-party LHM have different default ports', () => {
    expect(defaultPort('sm')).toBe('8086');
    expect(defaultPort('lhm')).toBe('8085');
  });

  it('preview shows the exact endpoint that will be polled', () => {
    expect(previewUrl('sm', '10.0.0.7', '8086')).toBe('http://10.0.0.7:8086/api/v1/tree');
    expect(previewUrl('lhm', '10.0.0.7', '8085')).toBe('http://10.0.0.7:8085/data.json');
  });

  it('preview falls back to a sample address and the default port while the fields are empty', () => {
    expect(previewUrl('sm', '', '')).toBe('http://192.168.1.5:8086/api/v1/tree');
    expect(previewUrl('lhm', '  ', ' ')).toBe('http://192.168.1.5:8085/data.json');
  });

  it('only an address is needed to add a server: the key is optional', () => {
    expect(canSubmitAdd('10.0.0.7')).toBe(true);
    expect(canSubmitAdd('  10.0.0.7  ')).toBe(true);
    expect(canSubmitAdd('')).toBe(false);
    expect(canSubmitAdd('   ')).toBe(false);
  });
});

describe('scan helpers', () => {
  it('the scan port comes from the port field only when it is a valid port', () => {
    expect(scanPortFrom('9100')).toBe(9100);
    expect(scanPortFrom(' 8086 ')).toBe(8086);
    expect(scanPortFrom('1')).toBe(1);
    expect(scanPortFrom('65535')).toBe(65535);
    for (const bad of ['', '0', '65536', '-1', 'abc', '80.5', '99999', '1e3', '123456'])
      expect(scanPortFrom(bad)).toBe(8086);
  });

  it('scan is offered only for SM-server in the add dialog and not while one is running', () => {
    expect(canScan('sm', 'add', false)).toBe(true);
    expect(canScan('sm', 'add', true)).toBe(false);
    expect(canScan('lhm', 'add', false)).toBe(false);
    expect(canScan('sm', 'edit', false)).toBe(false);
  });

  it('the summary names what was scanned and how many were found, with correct Russian plurals', () => {
    expect(scanSummary(response())).toBe('Просмотрено 254 адреса в 192.168.2.0/24: найдено 1.');
    expect(scanSummary(response({ scanned: 1, found: [] }))).toBe('Просмотрено 1 адрес в 192.168.2.0/24: найдено 0.');
    expect(scanSummary(response({ scanned: 5 }))).toContain('5 адресов');
    expect(scanSummary(response({ scanned: 21 }))).toContain('21 адрес ');
    expect(scanSummary(response({ scanned: 12 }))).toContain('12 адресов');
    expect(scanSummary(response({ ranges: ['10.0.0.0/24', '192.168.1.0/24'] }))).toContain('в 10.0.0.0/24, 192.168.1.0/24');
    expect(scanSummary(response({ ranges: [] }))).not.toContain(' в ');
  });

  it('a cut-off scan says the list may be incomplete', () => {
    expect(scanSummary(response({ timed_out: true }))).toContain('прерван по времени');
    expect(scanSummary(response({ timed_out: false }))).not.toContain('прерван');
  });

  it('a failed scan shows the reason from the backend, or a generic one', () => {
    expect(scanSummary(response({ ok: false, error: 'Порт — число от 1 до 65535.' }))).toBe('Порт — число от 1 до 65535.');
    expect(scanSummary(response({ ok: false, error: null }))).toBe('Поиск не удался.');
  });

  it('the label shows machine, address and version when known', () => {
    expect(foundLabel(found())).toBe('Example-Remote · 192.168.2.50:8086 · 1.1.0');
    expect(foundLabel(found({ version: '' }))).toBe('Example-Remote · 192.168.2.50:8086');
  });

  it('choosing a found machine fills the name, host and port of the form', () => {
    expect(applyFoundToForm(found({ port: 9100, machine: 'nas' }))).toEqual({ name: 'nas', ip: '192.168.2.50', port: '9100' });
  });

  it('a row is open, needs a key, or is already added (also when it was added a moment ago)', () => {
    expect(foundState(found())).toBe('open');
    expect(foundState(found({ auth_required: true }))).toBe('key');
    expect(foundState(found({ added: true }))).toBe('added');
    expect(foundState(found({ added: true, auth_required: true }))).toBe('added');
    expect(foundState(found(), ['http://192.168.2.50:8086'])).toBe('added');
    expect(foundState(found(), ['http://192.168.2.51:8086'])).toBe('open');
  });
});

describe('parseScanResponse', () => {
  it('keeps a well-formed response as is', () => {
    const raw = { ok: true, scanned: 254, ranges: ['192.168.2.0/24'], timed_out: false, error: null, found: [found()] };
    expect(parseScanResponse(raw)).toEqual({ ...raw, found: [found()] });
  });

  it('survives garbage instead of crashing the dialog', () => {
    for (const bad of [null, undefined, 5, 'x', [], {}]) {
      const r = parseScanResponse(bad);
      expect(r.ok).toBe(false);
      expect(r.found).toEqual([]);
      expect(r.ranges).toEqual([]);
    }
  });

  it('drops rows without an address or with an impossible port and fills in missing text', () => {
    const r = parseScanResponse({
      ok: true,
      found: [
        null, 'x', { host: '', port: 8086 }, { host: '10.0.0.1', port: 0 }, { host: '10.0.0.1', port: 70000 }, { host: '10.0.0.1', port: 80.5 },
        { host: '10.0.0.2', port: 8086 }
      ]
    });
    expect(r.found).toEqual([{
      url: 'http://10.0.0.2:8086', host: '10.0.0.2', port: 8086, machine: '10.0.0.2', server: '', version: '',
      auth_required: false, added: false
    }]);
  });

  it('cuts overlong strings and never trusts non-boolean flags', () => {
    const r = parseScanResponse({
      ok: true,
      found: [{ host: '10.0.0.2', port: 8086, machine: 'x'.repeat(500), version: 'v'.repeat(500), auth_required: 'yes', added: 1 }]
    });
    expect(r.found[0].machine).toHaveLength(64);
    expect(r.found[0].version).toHaveLength(32);
    expect(r.found[0].auth_required).toBe(false);
    expect(r.found[0].added).toBe(false);
  });

  it('keeps an error text and only string ranges', () => {
    const r = parseScanResponse({ ok: false, error: 'плохой диапазон', ranges: ['10.0.0.0/24', 5, null] });
    expect(r.error).toBe('плохой диапазон');
    expect(r.ranges).toEqual(['10.0.0.0/24']);
  });
});
