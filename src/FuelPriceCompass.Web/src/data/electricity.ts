// Electricity package offers, copied by hand from the Alexela website on SNAPSHOT_DATE. Package prices
// exist only on the supplier's own pages, so they are not in any public source. Prices are in s/kWh
// (cents per kWh) and include 24% VAT, as the Alexela pages show them.
//
// The spot price is not here: it comes from the API (Elering, public Nord Pool data).

export const SNAPSHOT_DATE = '2026-12-15';

export const PACKAGES_SOURCE = 'https://www.alexela.ee/et/elekter';

export type PackageKind = 'fixed' | 'exchange' | 'capped';

export interface ElectricityPackage {
  id: string;
  kind: PackageKind;
  /** Path on alexela.ee. */
  path: string;
  dayPrice?: number;
  nightPrice?: number;
  /** Added to the exchange price, s/kWh. */
  marginal?: number;
  /** Fixed base rate for exchange packages that have one, s/kWh. */
  baseRate?: number;
  /** Monthly fee, EUR. */
  monthlyFee: number;
  /** Capped package: included kWh and the price above it, s/kWh. */
  includedKwh?: number;
  overPrice?: number;
}

export const PACKAGES: ElectricityPackage[] = [
  {
    id: 'fixedTerm',
    kind: 'fixed',
    path: '/et/eraklient/elekter/tahtajaline-fikseeritud-hind-5',
    dayPrice: 13.6,
    nightPrice: 11.6,
    monthlyFee: 2.0,
  },
  {
    id: 'fixedFlex',
    kind: 'fixed',
    path: '/et/eraklient/elekter/paindlik-fiks-0',
    dayPrice: 14.7,
    nightPrice: 14.7,
    monthlyFee: 2.0,
  },
  {
    id: 'fixedPrice',
    kind: 'fixed',
    path: '/et/eraklient/elekter/fikseeritud-hinnaga-elekter-0',
    dayPrice: 19.1,
    nightPrice: 16.2,
    monthlyFee: 2.02,
  },
  {
    id: 'chooseYourself',
    kind: 'exchange',
    path: '/et/eraklient/elekter/vali-ise',
    marginal: 0.46,
    monthlyFee: 2.02,
  },
  {
    id: 'standby',
    kind: 'exchange',
    path: '/et/elekter/pingevaba-uhisarve-elektrilevi-vorguteenustega-22',
    baseRate: 18.9,
    marginal: 0.723,
    monthlyFee: 2.06,
  },
  {
    id: 'virtual',
    kind: 'exchange',
    path: '/et/eraklient/elekter/virtuaalaku-3kwh',
    marginal: 0.4,
    monthlyFee: 15.99,
  },
  {
    id: 'homeExchange',
    kind: 'exchange',
    path: '/et/elekter/alexela-kodupakett-elekter-uhisarve-elektrilevi-vorguteenusega-22',
    marginal: 0,
    monthlyFee: 5.99,
  },
  {
    id: 'exchange',
    kind: 'exchange',
    path: '/et/elekter/borsihinnaga-elekter-uhisarve-elektrilevi-vorguteenusega-22',
    marginal: 0.47,
    monthlyFee: 2.02,
  },
  {
    id: 'capped',
    kind: 'capped',
    path: '/et/eraklient/elekter/kindel-maht-0',
    includedKwh: 200,
    overPrice: 18.5,
    monthlyFee: 28.0,
  },
];

export interface MarketSummary {
  latestMonth: string;
  latestAverage: number;
  /** Mean of the last 12 monthly averages, cents per kWh without VAT. */
  average12m: number;
}

// First day of the current month, as the API writes months (yyyy-MM-dd).
export function currentMonthStart(now: Date = new Date()): string {
  return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}-01`;
}

// Works on the API's months (oldest first). The month still in progress is left out: a partial month
// would look like a price drop. The 12-month mean uses the complete months that are present.
export function summarizeMarket(
  months: { month: string; averageCentsPerKwh: number }[],
  currentMonth: string = currentMonthStart(),
): MarketSummary | null {
  const complete = months.filter((m) => m.month < currentMonth);
  const latest = complete.at(-1);
  if (!latest) return null;
  const last12 = complete.slice(-12);
  const average12m = last12.reduce((sum, m) => sum + m.averageCentsPerKwh, 0) / last12.length;
  return {
    latestMonth: latest.month,
    latestAverage: latest.averageCentsPerKwh,
    average12m,
  };
}

// The lowest day price among fixed-price packages: the figure a customer compares first.
export function cheapestFixedDay(packages: ElectricityPackage[]): ElectricityPackage | null {
  const fixed = packages.filter((p) => p.kind === 'fixed' && p.dayPrice !== undefined);
  if (fixed.length === 0) return null;
  return fixed.reduce((best, p) => (p.dayPrice! < best.dayPrice! ? p : best));
}
