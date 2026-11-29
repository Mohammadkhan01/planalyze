import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  BreakdownResult,
  Paged,
  Task,
  TaskInput,
  TaskQuery,
  TaskStats,
  TaskStatus,
  TaskSuggestion,
} from './models';

@Injectable({ providedIn: 'root' })
export class TaskApiService {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/tasks';

  list(query: TaskQuery): Observable<Paged<Task>> {
    let params = new HttpParams();
    if (query.status) params = params.set('status', query.status);
    if (query.priority) params = params.set('priority', query.priority);
    if (query.search?.trim()) params = params.set('search', query.search.trim());
    params = params.set('page', query.page ?? 1).set('pageSize', query.pageSize ?? 20);
    return this.http.get<Paged<Task>>(this.base, { params });
  }

  stats(): Observable<TaskStats> {
    return this.http.get<TaskStats>(`${this.base}/stats`);
  }

  create(input: TaskInput): Observable<Task> {
    return this.http.post<Task>(this.base, input);
  }

  update(id: string, input: TaskInput): Observable<Task> {
    return this.http.put<Task>(`${this.base}/${id}`, input);
  }

  changeStatus(id: string, status: TaskStatus): Observable<Task> {
    return this.http.patch<Task>(`${this.base}/${id}/status`, { status });
  }

  remove(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/${id}`);
  }

  addSubtask(id: string, title: string): Observable<Task> {
    return this.http.post<Task>(`${this.base}/${id}/subtasks`, { title });
  }

  toggleSubtask(id: string, subtaskId: string, isDone: boolean): Observable<Task> {
    return this.http.patch<Task>(`${this.base}/${id}/subtasks/${subtaskId}`, { isDone });
  }

  removeSubtask(id: string, subtaskId: string): Observable<Task> {
    return this.http.delete<Task>(`${this.base}/${id}/subtasks/${subtaskId}`);
  }

  analyze(title: string, description: string | null, dueDateUtc: string | null): Observable<TaskSuggestion> {
    return this.http.post<TaskSuggestion>('/api/ai/analyze', { title, description, dueDateUtc });
  }

  breakdown(id: string): Observable<BreakdownResult> {
    return this.http.post<BreakdownResult>(`${this.base}/${id}/ai/breakdown`, {});
  }
}
