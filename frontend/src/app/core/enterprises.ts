import { EnterpriseType } from './models';

export interface EnterpriseInfo {
  type: EnterpriseType;
  slug: string;
  label: string;
  group: 'Livestock' | 'Fish' | 'Crops';
  blurb: string;
}

export const ENTERPRISE_INFO: readonly EnterpriseInfo[] = [
  { type: 'Cattle', slug: 'cattle', label: 'Cattle', group: 'Livestock', blurb: 'Dairy and beef herds' },
  { type: 'Goat', slug: 'goat', label: 'Goats', group: 'Livestock', blurb: 'Goat pens and flocks' },
  { type: 'Poultry', slug: 'poultry', label: 'Poultry', group: 'Livestock', blurb: 'Broilers, layers and ducks' },
  { type: 'Fish', slug: 'fish', label: 'Fish', group: 'Fish', blurb: 'Pond culture' },
  { type: 'Vegetable', slug: 'vegetable', label: 'Vegetables', group: 'Crops', blurb: 'Plots and seasons' },
];

export const ENTERPRISE_GROUPS: readonly { label: EnterpriseInfo['group']; items: EnterpriseInfo[] }[] = [
  { label: 'Livestock', items: ENTERPRISE_INFO.filter((e) => e.group === 'Livestock') },
  { label: 'Fish', items: ENTERPRISE_INFO.filter((e) => e.group === 'Fish') },
  { label: 'Crops', items: ENTERPRISE_INFO.filter((e) => e.group === 'Crops') },
];

export const enterpriseBySlug = (slug: string | null | undefined): EnterpriseInfo | undefined =>
  ENTERPRISE_INFO.find((e) => e.slug === slug);

export const enterpriseByType = (type: EnterpriseType): EnterpriseInfo =>
  ENTERPRISE_INFO.find((e) => e.type === type)!;
