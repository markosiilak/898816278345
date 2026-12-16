import { afterEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, screen, waitFor } from '@testing-library/react';
import AdviceFeedback from '@/components/AdviceFeedback';
import { renderWithTheme } from '@/test/render';

afterEach(() => vi.restoreAllMocks());

// fetch gets a string, a URL or a Request; the component sends a string.
function requestUrl(input: RequestInfo | URL | undefined): string {
  if (input === undefined) return '';
  return typeof input === 'string' ? input : input instanceof URL ? input.href : input.url;
}

// The JSON the component posted, read from a recorded fetch call.
function sentBody(call: Parameters<typeof fetch> | undefined): unknown {
  const body = call?.[1]?.body;
  return typeof body === 'string' ? (JSON.parse(body) as unknown) : undefined;
}

describe('AdviceFeedback', () => {
  it('sends the product, the advice and a helpful answer', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(null, { status: 201 }));
    renderWithTheme(<AdviceFeedback product="Diesel" action="wait" />);

    fireEvent.click(screen.getByRole('button', { name: 'Jah' }));

    expect(await screen.findByRole('status')).toHaveTextContent('Aitäh tagasiside eest!');
    const [url] = fetchMock.mock.calls[0] ?? [];
    expect(requestUrl(url)).toMatch(/\/api\/feedback$/);
    expect(sentBody(fetchMock.mock.calls[0])).toEqual({ product: 'Diesel', action: 'wait', helpful: true });
  });

  it('sends a not-helpful answer', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(null, { status: 201 }));
    renderWithTheme(<AdviceFeedback product="Euro95" action="fill-now" />);

    fireEvent.click(screen.getByRole('button', { name: 'Ei' }));

    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(1));
    expect(sentBody(fetchMock.mock.calls[0])).toMatchObject({ helpful: false });
  });

  it('tells the reader when the answer could not be saved', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response('boom', { status: 500 }));
    vi.spyOn(console, 'warn').mockImplementation(() => {});
    renderWithTheme(<AdviceFeedback product="Diesel" action="wait" />);

    fireEvent.click(screen.getByRole('button', { name: 'Jah' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Tagasiside ei salvestunud');
  });
});
