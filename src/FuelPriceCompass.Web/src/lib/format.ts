import type { FuelProduct } from '@/api/types';
import i18n, { currentLanguage } from '@/lib/i18n';

export const products: { value: FuelProduct; labelKey: string }[] = [
  { value: 'Euro95', labelKey: 'products.Euro95' },
  { value: 'Diesel', labelKey: 'products.Diesel' },
  { value: 'HeatingOil', labelKey: 'products.HeatingOil' },
  { value: 'Lpg', labelKey: 'products.Lpg' },
];

export function productLabel(product: string): string {
  const found = products.find((p) => p.value.toLowerCase() === product.toLowerCase());
  return found ? i18n.t(found.labelKey) : product;
}

const LOCALES: Record<string, string> = { et: 'et-EE', en: 'en-GB', ru: 'ru-RU' };

function locale(): string {
  return LOCALES[currentLanguage()] ?? 'et-EE';
}

function numberFormatter(options?: Intl.NumberFormatOptions): Intl.NumberFormat {
  return new Intl.NumberFormat(locale(), options);
}

function dateFormatter(options: Intl.DateTimeFormatOptions): Intl.DateTimeFormat {
  return new Intl.DateTimeFormat(locale(), options);
}

export const formatPrice = (value: number) =>
  numberFormatter({ minimumFractionDigits: 3, maximumFractionDigits: 3 }).format(value);

export const formatEuro = (value: number) =>
  numberFormatter({
    style: 'currency',
    currency: 'EUR',
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  }).format(value);

// A change that rounds to zero shows no sign: "+0,000" reads as a rise.
export const formatDelta = (value: number) =>
  `${numberFormatter({
    minimumFractionDigits: 3,
    maximumFractionDigits: 3,
    signDisplay: Math.abs(value) < 0.0005 ? 'never' : 'always',
  }).format(value)} €/l`;

export const formatWeek = (isoDate: string) =>
  dateFormatter({ day: '2-digit', month: '2-digit', year: 'numeric' }).format(new Date(isoDate));

export const formatWeekLong = (isoDate: string) =>
  dateFormatter({ day: '2-digit', month: 'short', year: 'numeric' }).format(new Date(isoDate));

export const formatDateTime = (isoDate: string) =>
  dateFormatter({
    day: '2-digit',
    month: '2-digit',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
  }).format(new Date(isoDate));

export const formatCount = (value: number) => numberFormatter().format(value);

// Electricity prices are in cents with up to three decimals (0,723), but a whole cent needs none.
export const formatCents = (value: number) =>
  numberFormatter({ minimumFractionDigits: 0, maximumFractionDigits: 3 }).format(value);

export const formatMillions = (litres: number) =>
  numberFormatter({ minimumFractionDigits: 1, maximumFractionDigits: 1 }).format(litres / 1_000_000);

export const formatPercent = (value: number) =>
  `${numberFormatter({ minimumFractionDigits: 1, maximumFractionDigits: 1 }).format(value)}%`;

export const formatMonth = (isoDate: string) =>
  dateFormatter({ month: 'short', year: 'numeric' }).format(new Date(isoDate));

export function formatPriceValue(value: number): string {
  return formatPrice(value);
}

export function formatPercentValue(value: number): string {
  return formatPercent(value);
}

// Chart libraries pass tooltip and axis labels as `unknown`. Only strings and numbers are real labels;
// anything else (an object, undefined while the tooltip is inactive) becomes an empty string.
export function labelText(label: unknown): string {
  return typeof label === 'string' || typeof label === 'number' ? String(label) : '';
}
