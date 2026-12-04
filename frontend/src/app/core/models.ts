export type UserRole = 'Owner' | 'Manager' | 'Worker';
export type UnitType = 'Pond' | 'Shed' | 'Herd' | 'Plot' | 'Pen';
export type EnterpriseType = 'Fish' | 'Cattle' | 'Goat' | 'Poultry' | 'Vegetable';
export type CycleStatus = 'Active' | 'Closed';
export type ExpenseScope = 'Farm' | 'Enterprise' | 'Unit' | 'Cycle';
export type ExpenseNature = 'Operating' | 'Capital' | 'NonFarm';
export type AllocationMethod = 'Equal' | 'HeadCount' | 'Area';

export const UNIT_TYPES: readonly UnitType[] = ['Pond', 'Shed', 'Herd', 'Plot', 'Pen'];
export const ENTERPRISES: readonly EnterpriseType[] = ['Fish', 'Poultry', 'Cattle', 'Goat', 'Vegetable'];
export const SCOPES: readonly ExpenseScope[] = ['Farm', 'Enterprise', 'Unit', 'Cycle'];
export const NATURES: readonly ExpenseNature[] = ['Operating', 'Capital', 'NonFarm'];
export const METHODS: readonly AllocationMethod[] = ['Equal', 'HeadCount', 'Area'];

export const SCOPE_HELP: Record<ExpenseScope, string> = {
  Farm: 'Shared by every active cycle on the farm',
  Enterprise: 'Shared by active cycles of one enterprise',
  Unit: 'Shared by active cycles in one pond, shed or plot',
  Cycle: 'Charged to a single cycle',
};

export const NATURE_HELP: Record<ExpenseNature, string> = {
  Operating: 'Running cost, counted in profit',
  Capital: 'Long-lived asset, reported separately',
  NonFarm: 'Personal or unrelated, reported separately',
};

export interface User {
  id: string;
  email: string;
  displayName: string;
  role: UserRole;
  tenantId: string;
  tenantName: string;
  mustChangePassword?: boolean;
}

export interface AuthResponse {
  accessToken: string;
  expiresAtUtc: string;
  user: User;
  /** Only the mobile app receives this; a browser keeps it in an HttpOnly cookie. */
  refreshToken?: string;
}

export interface Farm {
  id: string;
  name: string;
  location: string | null;
}

export interface ProductionUnit {
  id: string;
  farmId: string;
  name: string;
  type: UnitType;
  area: number | null;
  isArchived: boolean;
}

export interface Cycle {
  id: string;
  farmId: string;
  unitId: string;
  unitName: string;
  enterprise: EnterpriseType;
  name: string;
  status: CycleStatus;
  startDate: string;
  endDate: string | null;
  headCount: number | null;
  expectedEndDate: string | null;
  expectedRevenue: number | null;
}

export interface TeamMember {
  id: string;
  email: string;
  displayName: string;
  role: UserRole;
  phone: string | null;
  alertChannel: AlertChannel;
  alertLanguage: 'en' | 'bn';
  passkeyCount?: number;
}

export interface Expense {
  id: string;
  farmId: string;
  scope: ExpenseScope;
  enterprise: EnterpriseType | null;
  unitId: string | null;
  unitName: string | null;
  cycleId: string | null;
  cycleName: string | null;
  category: string;
  nature: ExpenseNature;
  method: AllocationMethod;
  amount: number;
  expenseDate: string;
  coverageStart: string;
  coverageEnd: string;
  vendor: string | null;
  note: string | null;
  adjustsId: string | null;
  attachmentCount: number;
  onCredit: number;
  accountId: string | null;
}

export interface BillFile {
  id: string;
  expenseId: string;
  fileName: string;
  contentType: string;
  sizeBytes: number;
  uploadedBy: string;
  uploadedAtUtc: string;
}

export interface CreateExpense {
  id?: string;
  farmId: string;
  scope: ExpenseScope;
  enterprise: EnterpriseType | null;
  unitId: string | null;
  cycleId: string | null;
  category: string;
  nature: ExpenseNature;
  method: AllocationMethod;
  amount: number;
  expenseDate: string;
  coverageStart: string | null;
  coverageEnd: string | null;
  vendor: string | null;
  note: string | null;
  onCredit?: number | null;
  accountId?: string | null;
}

export interface PagedResult<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface ExpenseCategory {
  key: string;
  english: string;
  bangla: string;
}

export interface AllocationLine {
  cycleId: string | null;
  cycleName: string | null;
  enterprise: EnterpriseType | null;
  amount: number;
  days: number;
  isIdle: boolean;
}

export interface ExpenseAllocation {
  expenseId: string;
  amount: number;
  method: AllocationMethod;
  scope: ExpenseScope;
  explanation: string | null;
  lines: AllocationLine[];
  allocatedTotal: number;
}

export interface Sale {
  id: string;
  cycleId: string;
  cycleName: string;
  saleDate: string;
  product: string;
  quantity: number;
  quantityUnit: string;
  rate: number;
  amount: number;
  buyer: string | null;
  paidAmount: number;
  due: number;
}

export interface CreateSale {
  id?: string;
  cycleId: string;
  saleDate: string;
  product: string;
  quantity: number;
  quantityUnit: string;
  rate: number;
  buyer: string | null;
  paidAmount: number;
}

export interface CostBreakdown {
  category: string;
  amount: number;
}

export interface CyclePnl {
  cycleId: string;
  name: string;
  enterprise: EnterpriseType;
  from: string;
  to: string;
  revenue: number;
  directCost: number;
  allocatedCost: number;
  totalCost: number;
  profit: number;
  marginPercent: number | null;
  costPerHead: number | null;
  breakdown: CostBreakdown[];
}

export interface FarmPnlCycleRow {
  cycleId: string;
  name: string;
  enterprise: EnterpriseType;
  status: CycleStatus;
  revenue: number;
  cost: number;
  profit: number;
}

export interface FarmPnl {
  farmId: string;
  from: string;
  to: string;
  revenue: number;
  cycleCost: number;
  idleOverhead: number;
  profit: number;
  excludedSpending: number;
  cycles: FarmPnlCycleRow[];
  costByCategory: CostBreakdown[];
}

export interface ExpenseDraft {
  amount: number | null;
  category: string;
  scope: ExpenseScope;
  enterprise: EnterpriseType | null;
  farmId: string | null;
  unitId: string | null;
  cycleId: string | null;
  expenseDate: string;
  coverageStart: string;
  coverageEnd: string;
  nature: ExpenseNature;
  vendor: string | null;
  note: string | null;
  confidence: Record<string, number>;
  warnings: string[];
  provider: string;
}

export interface ApiProblem {
  title?: string;
  detail?: string;
  errors?: Record<string, string[]>;
}

export type OutlookStatus = 'NoForecast' | 'OnTrack' | 'Tight' | 'AtRisk';

export interface DailyPoint {
  date: string;
  cost: number;
  revenue: number;
}

export interface CycleOutlook {
  cycleId: string;
  name: string;
  enterprise: EnterpriseType;
  unitName: string;
  startDate: string;
  daysRunning: number;
  expectedEndDate: string | null;
  daysRemaining: number | null;
  pastExpectedEnd: boolean;
  expectedRevenue: number | null;
  costToday: number;
  avgDailyCost: number;
  costTrendPercent: number | null;
  costToDate: number;
  revenueToDate: number;
  profitToDate: number;
  projectedCost: number | null;
  projectedRevenue: number | null;
  projectedProfit: number | null;
  projectedMarginPercent: number | null;
  status: OutlookStatus;
}

export interface DailyOperations {
  farmId: string;
  date: string;
  costToday: number;
  idleCostToday: number;
  paidToday: number;
  revenueToday: number;
  avgDailyCost: number;
  monthCost: number;
  monthRevenue: number;
  monthProfit: number;
  projectedProfit: number | null;
  cyclesWithForecast: number;
  last14Days: DailyPoint[];
  cycles: CycleOutlook[];
}

export interface RoutineTask {
  id: string;
  farmId: string;
  title: string;
  start: string;
  end: string;
}

export interface RoutineItem {
  taskId: string;
  title: string;
  start: string;
  end: string;
  done: boolean;
  doneBy: string | null;
  doneAtUtc: string | null;
}

export interface RoutineDay {
  date: string;
  total: number;
  done: number;
  items: RoutineItem[];
}

export interface RoutineHistoryPoint {
  date: string;
  total: number;
  done: number;
}

export type CollectionKind = 'Eggs' | 'Milk' | 'Vegetable' | 'Other';

export interface CollectionEntry {
  id: string;
  farmId: string;
  cycleId: string | null;
  cycleName: string | null;
  date: string;
  kind: CollectionKind;
  product: string;
  quantity: number;
  unit: string;
  note: string | null;
  recordedBy: string;
  buyer: string | null;
  rate: number | null;
  amount: number | null;
  received: number | null;
  due: number | null;
}

export interface CollectionList {
  items: CollectionEntry[];
  totals: { product: string; unit: string; quantity: number }[];
}

export interface CreateCollection {
  id: string;
  farmId: string;
  cycleId: string | null;
  date: string;
  kind: CollectionKind;
  product: string | null;
  quantity: number;
  unit: string | null;
  note: string | null;
  buyer: string | null;
  rate: number | null;
  amountReceived: number | null;
}

export interface CollectionSuggestions {
  buyers: { name: string; rates: { product: string; rate: number }[] }[];
  vegetables: string[];
}

export interface BuyerBalance {
  name: string;
  deals: number;
  totalSold: number;
  paidAtSale: number;
  paidLater: number;
  due: number;
  lastDealDate: string;
}

export interface StatementLine {
  date: string;
  kind: 'Sale' | 'Payment';
  description: string;
  amount: number;
  paid: number;
  dueAfter: number;
}

export interface BuyerStatement {
  name: string;
  due: number;
  lines: StatementLine[];
}

export type LivestockEventKind = 'Birth' | 'Purchase' | 'Death' | 'Sold' | 'Slaughtered' | 'Lost';
export const LIVESTOCK_KINDS: readonly LivestockEventKind[] = ['Birth', 'Purchase', 'Death', 'Sold', 'Slaughtered', 'Lost'];

export interface CreateLivestockEvent {
  id: string;
  cycleId: string;
  date: string;
  kind: LivestockEventKind;
  count: number;
  note: string | null;
  buyer: string | null;
  ratePerHead: number | null;
  amountReceived: number | null;
}

export interface LivestockEvent {
  id: string;
  cycleId: string;
  cycleName: string;
  date: string;
  kind: LivestockEventKind;
  count: number;
  note: string | null;
  recordedBy: string;
  buyer: string | null;
  ratePerHead: number | null;
  amount: number | null;
  canDelete: boolean;
}

export interface LivestockSummary {
  cycleId: string;
  name: string;
  enterprise: EnterpriseType;
  unitName: string;
  started: number;
  births: number;
  purchases: number;
  deaths: number;
  sold: number;
  otherOut: number;
  current: number;
  mortalityPercent: number;
}

export type StockCategory = 'Feed' | 'Medicine' | 'Fertilizer' | 'Seed' | 'Other';
export const STOCK_CATEGORIES: readonly StockCategory[] = ['Feed', 'Medicine', 'Fertilizer', 'Seed', 'Other'];
export type StockMovementKind = 'In' | 'Use' | 'Adjust';

export interface StockItem {
  id: string;
  farmId: string;
  name: string;
  category: StockCategory;
  unit: string;
  reorderLevel: number;
  balance: number;
  isLow: boolean;
  lastMovement: string | null;
}

export interface StockItemBody {
  id?: string;
  farmId?: string;
  name: string;
  category: StockCategory;
  unit: string;
  reorderLevel: number;
}

export interface CreateStockMovement {
  id: string;
  itemId: string;
  date: string;
  kind: StockMovementKind;
  quantity: number;
  totalCost: number | null;
  cycleId: string | null;
  note: string | null;
  supplier: string | null;
  recordAsExpense: boolean;
  paidNow?: number | null;
  accountId?: string | null;
}

export interface StockMovement {
  id: string;
  itemId: string;
  itemName: string;
  date: string;
  kind: StockMovementKind;
  quantity: number;
  unit: string;
  totalCost: number | null;
  cycleName: string | null;
  note: string | null;
  recordedBy: string;
  bookedAsExpense: boolean;
}

export type AttendanceStatus = 'Present' | 'HalfDay' | 'Absent';
export type WagePaymentKind = 'Salary' | 'Advance';

export interface Employee {
  id: string;
  farmId: string;
  name: string;
  phone: string | null;
  dailyWage: number;
  daysThisMonth: number;
  earnedThisMonth: number;
  paidThisMonth: number;
  balance: number;
}

export interface AttendanceRow {
  employeeId: string;
  name: string;
  dailyWage: number;
  status: AttendanceStatus | null;
}

export interface WageStatementLine {
  date: string;
  kind: string;
  description: string;
  earned: number;
  paid: number;
  balanceAfter: number;
}

export interface WageStatement {
  employeeId: string;
  name: string;
  balance: number;
  lines: WageStatementLine[];
}

export interface Alert {
  kind: 'routine-missed' | 'stock-low' | 'mortality-high' | 'cycle-overdue' | 'buyer-due' | 'wages-due' | 'supplier-due' | 'calving-soon' | 'weigh-due';
  severity: 'warning' | 'critical';
  subject: string | null;
  detail: string | null;
  amount: number | null;
  days: number | null;
  link: string;
}

export interface DuplicateBuyers {
  names: string[];
  suggested: string;
}

export interface Queued {
  queued: true;
}

export function isQueued(value: unknown): value is Queued {
  return typeof value === 'object' && value !== null && (value as Queued).queued === true;
}

export type AlertChannel = 'None' | 'Sms' | 'WhatsApp';

export interface NotificationHistory {
  date: string;
  kind: string;
  channel: AlertChannel;
  status: 'Pending' | 'Sent' | 'Failed' | 'Skipped';
  alertCount: number;
  detail: string | null;
}

export interface NotificationSettings {
  phone: string | null;
  channel: AlertChannel;
  language: 'en' | 'bn';
  providerReady: boolean;
  provider: string;
  digestHour: number;
  recent: NotificationHistory[];
}

export interface BatchOutput {
  product: string;
  unit: string;
  quantity: number;
  revenue: number;
  isMain: boolean;
  costPerUnit: number | null;
}

export interface BatchPerformance {
  cycleId: string;
  name: string;
  enterprise: EnterpriseType;
  unitName: string;
  status: CycleStatus;
  startDate: string;
  endDate: string | null;
  days: number;
  started: number;
  current: number;
  deaths: number;
  mortalityPercent: number;
  totalCost: number;
  feedCost: number;
  revenue: number;
  profit: number;
  costPerHead: number | null;
  feedKg: number;
  feedInOtherUnits: boolean;
  kgSold: number;
  weightGainKg: number | null;
  feedConversion: number | null;
  costPerKg: number | null;
  costPerKgGain: number | null;
  perHeadPerDay: number | null;
  outputs: BatchOutput[];
}

export interface SupplierBalance {
  name: string;
  bills: number;
  onCredit: number;
  opening: number;
  paid: number;
  due: number;
  lastDate: string;
}

export interface SupplierStatementLine {
  date: string;
  kind: string;
  description: string;
  owed: number;
  paid: number;
  dueAfter: number;
}

export interface SupplierStatement {
  name: string;
  due: number;
  lines: SupplierStatementLine[];
}

export type MoneyAccountKind = 'Cash' | 'Bank' | 'MobileBanking';
export type AccountEntryKind = 'OwnerIn' | 'OwnerOut' | 'Transfer' | 'OtherIn' | 'OtherOut';

export interface MoneyAccount {
  id: string;
  name: string;
  kind: MoneyAccountKind;
  openingBalance: number;
  openingDate: string;
  isDefault: boolean;
  balance: number;
}

export interface CashLine {
  date: string;
  kind: string;
  description: string;
  accountId: string;
  accountName: string;
  moneyIn: number;
  moneyOut: number;
  balance: number;
  entryId: string | null;
  canDelete: boolean;
}

export interface CashBook {
  farmId: string;
  from: string;
  to: string;
  openingBalance: number;
  totalIn: number;
  totalOut: number;
  closingBalance: number;
  accounts: MoneyAccount[];
  lines: CashLine[];
}

export type AnimalSex = 'Female' | 'Male';
export type AnimalStatus = 'Active' | 'Sold' | 'Dead';
export type AnimalPurpose = 'Fattening' | 'Dairy' | 'Breeding';
export type AnimalEventKind = 'Breeding' | 'Calving' | 'Note';
export type MilkSession = 'Morning' | 'Evening';

export const ANIMAL_PURPOSES: AnimalPurpose[] = ['Fattening', 'Dairy', 'Breeding'];

export interface AnimalListItem {
  id: string;
  tag: string;
  name: string | null;
  species: EnterpriseType;
  sex: AnimalSex;
  breed: string | null;
  ageMonths: number | null;
  purpose: AnimalPurpose;
  status: AnimalStatus;
  cycleId: string | null;
  cycleName: string | null;
  latestKg: number | null;
  latestKgDate: string | null;
  dailyGainKg: number | null;
  milkPerDay: number | null;
  expectedCalving: string | null;
  daysInMilk: number | null;
  sire: string | null;
  dam: string | null;
}

export interface AnimalWeight {
  id: string;
  date: string;
  kg: number;
  note: string | null;
  recordedBy: string;
  canDelete: boolean;
}

export interface AnimalMilkDay {
  date: string;
  morning: number | null;
  evening: number | null;
  total: number;
}

export interface AnimalEvent {
  id: string;
  date: string;
  kind: AnimalEventKind;
  detail: string | null;
  method: string | null;
  calves: number | null;
  expectedCalving: string | null;
  note: string | null;
  recordedBy: string;
}

export interface AnimalRelative {
  id: string;
  tag: string;
  name: string | null;
  sex: AnimalSex;
  birthDate: string | null;
  status: AnimalStatus;
}

export interface AnimalDetail {
  summary: AnimalListItem;
  birthDate: string | null;
  acquiredDate: string | null;
  purchasePrice: number | null;
  targetPrice: number | null;
  exitDate: string | null;
  exitPrice: number | null;
  note: string | null;
  sireId: string | null;
  damId: string | null;
  sireText: string | null;
  damText: string | null;
  weights: AnimalWeight[];
  milk: AnimalMilkDay[];
  events: AnimalEvent[];
  offspring: AnimalRelative[];
  canEdit: boolean;
}

export interface AnimalBody {
  id?: string;
  farmId: string;
  species: EnterpriseType;
  tag: string;
  name: string | null;
  sex: AnimalSex;
  breed: string | null;
  birthDate: string | null;
  purpose: AnimalPurpose;
  sireId: string | null;
  damId: string | null;
  sireText: string | null;
  damText: string | null;
  acquiredDate: string | null;
  purchasePrice: number | null;
  targetPrice: number | null;
  cycleId: string | null;
  note: string | null;
}

export interface MilkSheetRow {
  animalId: string;
  tag: string;
  name: string | null;
  morning: number | null;
  evening: number | null;
  averageLastWeek: number | null;
}

export interface EidPlanRow {
  animalId: string;
  tag: string;
  name: string | null;
  species: EnterpriseType;
  cycleName: string | null;
  latestKg: number | null;
  latestKgDate: string | null;
  daysSinceWeighed: number | null;
  dailyGainKg: number | null;
  gainAssumed: boolean;
  projectedKg: number | null;
  daysToWantedKg: number | null;
  expectedPrice: number | null;
  priceBasis: string | null;
  costSoFar: number | null;
  extraCost: number | null;
  projectedProfit: number | null;
  flag: 'no-weight' | 'needs-gain' | 'not-gaining' | 'weigh-again' | 'below-wanted' | 'on-track';
}

export interface EidPlan {
  farmId: string;
  targetDate: string;
  daysToTarget: number;
  animals: number;
  counted: number;
  expectedTotal: number;
  costTotal: number;
  profitTotal: number;
  needWeighing: number;
  rows: EidPlanRow[];
}

export interface AnimalExitBody {
  id: string;
  status: 'Sold' | 'Dead';
  date: string;
  buyer: string | null;
  price: number | null;
  amountReceived: number | null;
}
