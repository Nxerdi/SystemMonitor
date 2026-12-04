import { describe, expect, it } from 'vitest';
import { applyAndConfirm, tuningChanges, tuningDraft, tuningProblem, type TuningDevice, type TuningView } from './gpuControl';
describe('one-click GPU apply', () => {
  it('immediately confirms the exact trial returned by apply', async () => {
    const commands: Record<string, unknown>[] = [];
    const result = await applyAndConfirm({ operation: 'apply', gpu_id: 'GPU-A' }, async command => {
      commands.push(command);
      return { ok: true, trial_id: command.operation === 'apply' ? 'trial-1' : null } as TuningView;
    });
    expect(commands).toEqual([{ operation: 'apply', gpu_id: 'GPU-A' }, { operation: 'confirm', gpu_id: 'GPU-A', trial_id: 'trial-1' }]);
    expect(result.trial_id).toBeNull();
  });
  it('does not confirm a rejected apply or a read-only state request', async () => {
    for (const operation of ['apply', 'state']) {
      let calls = 0;
      await applyAndConfirm({ operation }, async () => { calls++; return { ok: operation === 'state', trial_id: 'existing' } as TuningView; });
      expect(calls).toBe(1);
    }
  });
});
const device: TuningDevice = {
  id: 'GPU-A', name: 'NVIDIA', temperature: 40, power: 30, load: 0, core_clock_mhz: 1000, memory_clock_mhz: 7000,
  power_range: { min: 100, max: 200 }, core_range: null, memory_range: { min: -1000, max: 2000 }, fan_range: { min: 30, max: 100 }, fans: [],
  current: { power_watts: 150, core_offset_mhz: 0, memory_offset_mhz: 0, fan_mode: 'auto', fan_percent: 60, fan_curve: [{ temperature: 40, percent: 40 }, { temperature: 75, percent: 90 }], temperature_limit: 79 }
};
describe('GPU tuning form', () => {
  it('allows only a power reduction above the temperature threshold', () => {
    const hot = { ...device, temperature: 84, core_range: { min: -1000, max: 1000 } };
    const reduced = { ...tuningDraft(hot), power_watts: 120 };
    expect(tuningProblem(hot, reduced)).toBeNull();
    expect(tuningProblem(hot, { ...reduced, core_offset_mhz: 100 })).not.toBeNull();
    expect(tuningProblem(hot, { ...reduced, power_watts: 180 })).not.toBeNull();
    expect(tuningProblem({ ...hot, temperature: null }, reduced)).not.toBeNull();
  });
  it('omits unsupported controls without mutating telemetry', () => {
    expect(tuningDraft(device).core_offset_mhz).toBeNull(); expect(device.current.core_offset_mhz).toBe(0);
    expect(tuningProblem(device, tuningDraft(device))).toBeNull();
  });
  it('describes edits and rejects values outside the card limits', () => {
    const before = tuningDraft(device); const next = { ...before, power_watts: 250 };
    expect(tuningChanges(before, next)).toEqual(['Мощность: 150 → 250 Вт']);
    expect(tuningProblem(device, next)).toContain('Мощность');
  });
  it('rejects curves that lower cooling at a higher temperature', () => {
    expect(tuningProblem(device, { ...tuningDraft(device), fan_mode: 'curve', fan_curve: [{ temperature: 40, percent: 90 }, { temperature: 70, percent: 40 }] })).toContain('возрастать');
  });
  it('disallows tuning without temperature feedback', () => {
    expect(tuningProblem({ ...device, temperature: null }, tuningDraft(device))).toContain('температуры');
  });
  it('prepares a valid manual target when auto cooling is below the manual minimum', () => {
    const draft = tuningDraft({ ...device, current: { ...device.current, fan_percent: 22 } });
    expect(draft.fan_percent).toBe(30);
    expect(tuningProblem(device, { ...draft, fan_mode: 'curve' })).toBeNull();
  });
  it('validates curve identity and disallows mixing V/F with a core offset', () => {
    const vf = { ...device, vf_curve: { points: Array.from({ length: 30 }, (_, i) => ({ index: i, voltage_uv: 450000 + i * 6250, frequency_khz: 800000 + i * 15000, offset_khz: 0 })) } };
    const settings = { ...tuningDraft(vf), vf_curve: vf.vf_curve.points.map(({ index, voltage_uv, offset_khz }) => ({ index, voltage_uv, offset_khz })) };
    expect(tuningProblem(vf, settings)).toBeNull();
    expect(tuningProblem(vf, { ...settings, core_offset_mhz: 0 })).toContain('одновременно');
    settings.vf_curve[10].voltage_uv++;
    expect(tuningProblem(vf, settings)).toContain('Недопустимые');
  });
});
