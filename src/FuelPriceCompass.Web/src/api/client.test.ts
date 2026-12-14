import { afterEach, describe, expect, it, vi } from 'vitest';
import { api } from '@/api/client';

afterEach(() => vi.restoreAllMocks());

describe('api client error handling', () => {
  it('shows a translated message, never the raw server body', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      new Response('Unknown product English stack trace', { status: 500 }),
    );
    const warn = vi.spyOn(console, 'warn').mockImplementation(() => {});

    await expect(api.health()).rejects.toThrow('API vastas staatusega 500');
    expect(warn).toHaveBeenCalledWith(expect.stringContaining('Unknown product'));
  });

  it('returns parsed JSON on success', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      new Response(JSON.stringify({ status: 'ok' }), { status: 200 }),
    );
    await expect(api.health()).resolves.toEqual({ status: 'ok' });
  });
});

describe('api client POST', () => {
  it('accepts an empty 201 response', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(null, { status: 201 }));
    await expect(api.feedback({ product: 'Diesel', action: 'wait', helpful: true })).resolves.toBeUndefined();
  });
});
