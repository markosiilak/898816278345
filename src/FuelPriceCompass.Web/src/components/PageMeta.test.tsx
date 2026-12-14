import { render } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { describe, expect, it } from 'vitest';
import PageMeta from '@/components/PageMeta';
import i18n from '@/lib/i18n';

describe('PageMeta', () => {
  it('puts translated title and description into the head', async () => {
    await i18n.changeLanguage('en');
    render(
      <MemoryRouter initialEntries={['/prices']}>
        <PageMeta />
      </MemoryRouter>,
    );
    expect(document.title).toBe(i18n.t('meta.prices.title'));
    expect(document.head.querySelector('meta[name="description"]')?.getAttribute('content')).toBe(
      i18n.t('meta.prices.description'),
    );
    expect(document.head.querySelector('link[rel="canonical"]')?.getAttribute('href')).toMatch(/\/prices$/);
  });

  it('uses the page text on a sub page and the site text on the home page', async () => {
    await i18n.changeLanguage('et');
    const { unmount } = render(
      <MemoryRouter initialEntries={['/demand']}>
        <PageMeta />
      </MemoryRouter>,
    );
    expect(document.title).toBe(i18n.t('meta.demand.title'));
    unmount();
    render(
      <MemoryRouter initialEntries={['/']}>
        <PageMeta />
      </MemoryRouter>,
    );
    expect(document.title).toBe(i18n.t('app.title'));
  });
});
