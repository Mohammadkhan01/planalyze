import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  Cycle, CyclePnl, CreateExpense, DailyOperations, CreateSale, EnterpriseType, Expense, ExpenseAllocation, ExpenseCategory, ExpenseDraft,
  Farm, FarmPnl, PagedResult, ProductionUnit, Sale, TeamMember, UnitType, UserRole,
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

  draftExpense(text: string): Observable<ExpenseDraft> {
    return this.http.post<ExpenseDraft>(`${API}/ai/expense-draft`, { text, locale: null });
  }

  team(): Observable<TeamMember[]> {
    return this.http.get<TeamMember[]>(`${API}/users`);
  }
  addMember(body: { email: string; displayName: string; password: string; role: UserRole }): Observable<TeamMember> {
    return this.http.post<TeamMember>(`${API}/users`, body);
  }
}
