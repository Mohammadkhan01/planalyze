import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { OfflineQueue } from './offline-queue.service';
import {
  Cycle, CyclePnl, CreateExpense, DailyOperations, CreateSale, EnterpriseType, Expense, ExpenseAllocation, ExpenseCategory, ExpenseDraft,
  BillFile, BuyerBalance, BuyerStatement, CollectionList, CollectionEntry, CollectionSuggestions, CreateCollection,
  Alert, CreateLivestockEvent, CreateStockMovement, DuplicateBuyers, Employee, AttendanceRow, AttendanceStatus, LivestockEvent, LivestockSummary,
  Queued, StockItem, StockItemBody, StockMovement, WagePaymentKind, WageStatement,
  Farm, FarmPnl, PagedResult, ProductionUnit, RoutineDay, RoutineHistoryPoint, RoutineItem, RoutineTask, Sale, TeamMember, UnitType, UserRole,
} from './models';

const API = '/api/v1';

function params(values: Record<string, string | number | undefined | null>): HttpParams {
  let p = new HttpParams();
  for (const [key, value] of Object.entries(values)) {
    if (value !== undefined && value !== null && value !== '') p = p.set(key, String(value));
  }
  return p;
}

export interface ExpenseFilter {
  farmId?: string;
  category?: string;
  from?: string;
  to?: string;
  page?: number;
  pageSize?: number;
}

@Injectable({ providedIn: 'root' })
export class FarmApi {
  private readonly http = inject(HttpClient);
  private readonly offline = inject(OfflineQueue);

  farms(): Observable<Farm[]> {
    return this.http.get<Farm[]>(`${API}/farms`);
  }
  createFarm(name: string, location: string | null): Observable<Farm> {
    return this.http.post<Farm>(`${API}/farms`, { name, location });
  }

  units(farmId?: string): Observable<ProductionUnit[]> {
    return this.http.get<ProductionUnit[]>(`${API}/units`, { params: params({ farmId }) });
  }
  createUnit(body: { farmId: string; name: string; type: UnitType; area: number | null }): Observable<ProductionUnit> {
    return this.http.post<ProductionUnit>(`${API}/units`, body);
  }
  archiveUnit(id: string): Observable<void> {
    return this.http.post<void>(`${API}/units/${id}/archive`, {});
  }

  cycles(farmId?: string): Observable<Cycle[]> {
    return this.http.get<Cycle[]>(`${API}/cycles`, { params: params({ farmId }) });
  }
  startCycle(body: {
    unitId: string; enterprise: EnterpriseType; name: string; startDate: string; headCount: number | null;
    expectedEndDate: string | null; expectedRevenue: number | null;
  }): Observable<Cycle> {
    return this.http.post<Cycle>(`${API}/cycles`, body);
  }
  setForecast(id: string, expectedEndDate: string | null, expectedRevenue: number | null): Observable<Cycle> {
    return this.http.put<Cycle>(`${API}/cycles/${id}/forecast`, { expectedEndDate, expectedRevenue });
  }
  closeCycle(id: string, endDate: string): Observable<Cycle> {
    return this.http.post<Cycle>(`${API}/cycles/${id}/close`, { endDate });
  }
  cyclePnl(id: string): Observable<CyclePnl> {
    return this.http.get<CyclePnl>(`${API}/cycles/${id}/pnl`);
  }

  categories(): Observable<ExpenseCategory[]> {
    return this.http.get<ExpenseCategory[]>(`${API}/expense-categories`);
  }
  expenses(filter: ExpenseFilter): Observable<PagedResult<Expense>> {
    return this.http.get<PagedResult<Expense>>(`${API}/expenses`, { params: params({ ...filter }) });
  }
  billFiles(expenseId: string): Observable<BillFile[]> {
    return this.http.get<BillFile[]>(`${API}/expenses/${expenseId}/attachments`);
  }
  uploadBill(expenseId: string, file: File): Observable<BillFile> {
    const body = new FormData();
    body.append('file', file, file.name);
    return this.http.post<BillFile>(`${API}/expenses/${expenseId}/attachments`, body);
  }
  billBlob(id: string): Observable<Blob> {
    return this.http.get(`${API}/expense-attachments/${id}`, { responseType: 'blob' });
  }
  deleteBill(id: string): Observable<void> {
    return this.http.delete<void>(`${API}/expense-attachments/${id}`);
  }
  createExpense(body: CreateExpense): Observable<Expense> {
    return this.http.post<Expense>(`${API}/expenses`, body);
  }
  adjustExpense(id: string, adjustmentId: string, delta: number, note: string | null): Observable<Expense> {
    return this.http.post<Expense>(`${API}/expenses/${id}/adjust`, { id: adjustmentId, delta, note });
  }
  allocation(id: string): Observable<ExpenseAllocation> {
    return this.http.get<ExpenseAllocation>(`${API}/expenses/${id}/allocation`);
  }

  sales(cycleId?: string): Observable<Sale[]> {
    return this.http.get<Sale[]>(`${API}/sales`, { params: params({ cycleId }) });
  }
  createSale(body: CreateSale): Observable<Sale> {
    return this.http.post<Sale>(`${API}/sales`, body);
  }

  farmPnl(farmId: string, from: string, to: string): Observable<FarmPnl> {
    return this.http.get<FarmPnl>(`${API}/reports/farm-pnl`, { params: params({ farmId, from, to }) });
  }

  dailyOperations(farmId: string, date?: string): Observable<DailyOperations> {
    return this.http.get<DailyOperations>(`${API}/reports/daily-operations`, { params: params({ farmId, date }) });
  }

  routineTasks(farmId: string): Observable<RoutineTask[]> {
    return this.http.get<RoutineTask[]>(`${API}/routine/tasks`, { params: params({ farmId }) });
  }
  routineDay(farmId: string, date?: string): Observable<RoutineDay> {
    return this.http.get<RoutineDay>(`${API}/routine/day`, { params: params({ farmId, date }) });
  }
  routineHistory(farmId: string, days = 7): Observable<RoutineHistoryPoint[]> {
    return this.http.get<RoutineHistoryPoint[]>(`${API}/routine/history`, { params: params({ farmId, days }) });
  }
  setTaskDone(taskId: string, date: string, done: boolean): Observable<RoutineItem | Queued> {
    return this.offline.send<RoutineItem>('PUT', `${API}/routine/tasks/${taskId}/completions/${date}`, { done }, 'Daily routine tick');
  }
  addRoutineTask(body: { farmId: string; title: string; start: string; end: string }): Observable<RoutineTask> {
    return this.http.post<RoutineTask>(`${API}/routine/tasks`, body);
  }
  updateRoutineTask(id: string, body: { title: string; start: string; end: string }): Observable<RoutineTask> {
    return this.http.put<RoutineTask>(`${API}/routine/tasks/${id}`, body);
  }
  removeRoutineTask(id: string): Observable<void> {
    return this.http.delete<void>(`${API}/routine/tasks/${id}`);
  }
  createStarterRoutine(farmId: string): Observable<RoutineTask[]> {
    return this.http.post<RoutineTask[]>(`${API}/routine/tasks/starter`, {}, { params: params({ farmId }) });
  }

  collections(farmId: string, from?: string, to?: string): Observable<CollectionList> {
    return this.http.get<CollectionList>(`${API}/collections`, { params: params({ farmId, from, to }) });
  }
  collectionSuggestions(farmId: string): Observable<CollectionSuggestions> {
    return this.http.get<CollectionSuggestions>(`${API}/collections/suggestions`, { params: params({ farmId }) });
  }
  createCollection(body: CreateCollection): Observable<CollectionEntry | Queued> {
    return this.offline.send<CollectionEntry>('POST', `${API}/collections`, body, 'Collection');
  }

  buyers(farmId: string): Observable<BuyerBalance[]> {
    return this.http.get<BuyerBalance[]>(`${API}/buyers`, { params: params({ farmId }) });
  }
  buyerStatement(farmId: string, buyer: string): Observable<BuyerStatement> {
    return this.http.get<BuyerStatement>(`${API}/buyers/statement`, { params: params({ farmId, buyer }) });
  }
  recordBuyerPayment(body: { id: string; farmId: string; buyer: string; date: string; amount: number; note: string | null }): Observable<unknown> {
    return this.offline.send('POST', `${API}/buyers/payments`, body, 'Buyer payment');
  }
  buyerDuplicates(farmId: string): Observable<DuplicateBuyers[]> {
    return this.http.get<DuplicateBuyers[]>(`${API}/buyers/duplicates`, { params: params({ farmId }) });
  }
  mergeBuyers(farmId: string, from: string, into: string): Observable<number> {
    return this.http.post<number>(`${API}/buyers/merge`, { farmId, from, into });
  }

  alerts(farmId: string): Observable<Alert[]> {
    return this.http.get<Alert[]>(`${API}/alerts`, { params: params({ farmId }) });
  }

  livestockSummary(farmId: string): Observable<LivestockSummary[]> {
    return this.http.get<LivestockSummary[]>(`${API}/livestock/summary`, { params: params({ farmId }) });
  }
  livestockEvents(farmId: string, days = 30): Observable<LivestockEvent[]> {
    return this.http.get<LivestockEvent[]>(`${API}/livestock/events`, { params: params({ farmId, days }) });
  }
  recordLivestockEvent(body: CreateLivestockEvent): Observable<LivestockEvent | Queued> {
    return this.offline.send<LivestockEvent>('POST', `${API}/livestock/events`, body, 'Livestock entry');
  }
  deleteLivestockEvent(id: string): Observable<void> {
    return this.http.delete<void>(`${API}/livestock/events/${id}`);
  }

  stockItems(farmId: string): Observable<StockItem[]> {
    return this.http.get<StockItem[]>(`${API}/stock/items`, { params: params({ farmId }) });
  }
  createStockItem(body: StockItemBody): Observable<StockItem> {
    return this.http.post<StockItem>(`${API}/stock/items`, body);
  }
  updateStockItem(id: string, body: StockItemBody): Observable<StockItem> {
    return this.http.put<StockItem>(`${API}/stock/items/${id}`, body);
  }
  retireStockItem(id: string): Observable<void> {
    return this.http.delete<void>(`${API}/stock/items/${id}`);
  }
  recordStock(body: CreateStockMovement): Observable<StockMovement | Queued> {
    return this.offline.send<StockMovement>('POST', `${API}/stock/movements`, body, 'Stock entry');
  }
  stockHistory(farmId: string, itemId?: string, days = 30): Observable<StockMovement[]> {
    return this.http.get<StockMovement[]>(`${API}/stock/movements`, { params: params({ farmId, itemId, days }) });
  }

  employees(farmId: string): Observable<Employee[]> {
    return this.http.get<Employee[]>(`${API}/wages/employees`, { params: params({ farmId }) });
  }
  addEmployee(body: { id?: string; farmId: string; name: string; phone: string | null; dailyWage: number }): Observable<Employee> {
    return this.http.post<Employee>(`${API}/wages/employees`, body);
  }
  updateEmployee(id: string, body: { name: string; phone: string | null; dailyWage: number }): Observable<Employee> {
    return this.http.put<Employee>(`${API}/wages/employees/${id}`, body);
  }
  retireEmployee(id: string): Observable<void> {
    return this.http.delete<void>(`${API}/wages/employees/${id}`);
  }
  attendance(farmId: string, date: string): Observable<AttendanceRow[]> {
    return this.http.get<AttendanceRow[]>(`${API}/wages/attendance`, { params: params({ farmId, date }) });
  }
  setAttendance(employeeId: string, date: string, status: AttendanceStatus): Observable<AttendanceRow | Queued> {
    return this.offline.send<AttendanceRow>('PUT', `${API}/wages/attendance`, { employeeId, date, status }, 'Attendance');
  }
  payWages(body: { id: string; employeeId: string; date: string; amount: number; kind: WagePaymentKind; note: string | null; recordAsExpense: boolean }): Observable<unknown> {
    return this.http.post(`${API}/wages/payments`, body);
  }
  wageStatement(employeeId: string): Observable<WageStatement> {
    return this.http.get<WageStatement>(`${API}/wages/employees/${employeeId}/statement`);
  }

  downloadCsv(path: string, query: Record<string, string | undefined>): Observable<{ blob: Blob; filename: string }> {
    return this.http.get(`${API}/exports/${path}`, { params: params(query), responseType: 'blob', observe: 'response' }).pipe(
      map((r) => {
        const header = r.headers.get('content-disposition') ?? '';
        const match = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(header);
        return { blob: r.body as Blob, filename: match ? decodeURIComponent(match[1]) : `farmops-${path}.csv` };
      }),
    );
  }

  draftExpense(text: string): Observable<ExpenseDraft> {
    return this.http.post<ExpenseDraft>(`${API}/ai/expense-draft`, { text, locale: null });
  }

  team(): Observable<TeamMember[]> {
    return this.http.get<TeamMember[]>(`${API}/users`);
  }
  resetMemberPassword(id: string, temporaryPassword: string): Observable<void> {
    return this.http.post<void>(`${API}/users/${id}/reset-password`, { temporaryPassword });
  }
  addMember(body: { email: string; displayName: string; password: string; role: UserRole }): Observable<TeamMember> {
    return this.http.post<TeamMember>(`${API}/users`, body);
  }
}
