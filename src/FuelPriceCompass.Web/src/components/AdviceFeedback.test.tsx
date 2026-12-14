import { afterEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, screen, waitFor } from '@testing-library/react';
import AdviceFeedback from '@/components/AdviceFeedback';
import { renderWithTheme } from '@/test/render';

afterEach(() => vi.restoreAllMocks());

describe('AdviceFeedback', () => {
  it('sends the product, the advice and a helpful answer', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(null, { status: 201 }));
    renderWithTheme(<AdviceFeedback product="Diesel" action="wait" />);

    fireEvent.click(screen.getByRole('button', { name: 'Jah' }));

    expect(await screen.findByRole('status')).toHaveTextContent('Aitäh tagasiside eest!');
    const [url, init] = fetchMock.mock.calls[0];
    expect(String(url)).toMatch(/\/api\/feedback$/);
    expect(JSON.parse(String(init?.body))).toEqual({ product: 'Diesel', action: 'wait', helpful: true });
  });

  it('sends a not-helpful answer', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(null, { status: 201 }));
    renderWithTheme(<AdviceFeedback product="Euro95" action="fill-now" />);

    fireEvent.click(screen.getByRole('button', { name: 'Ei' }));

    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(1));
    expect(JSON.parse(String(fetchMock.mock.calls[0][1]?.body)).helpful).toBe(false);
  });

  it('tells the reader when the answer could not be saved', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response('boom', { status: 500 }));
    vi.spyOn(console, 'warn').mockImplementation(() => {});
    renderWithTheme(<AdviceFeedback product="Diesel" action="wait" />);

    fireEvent.click(screen.getByRole('button', { name: 'Jah' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Tagasiside ei salvestunud');
  });
});
