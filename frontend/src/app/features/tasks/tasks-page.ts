import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Subject, debounceTime, distinctUntilChanged } from 'rxjs';
import { describeError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import {
  Paged,
  STATUS_LABELS,
  TASK_PRIORITIES,
  TASK_STATUSES,
  Task,
  TaskPriority,
  TaskStats,
  TaskStatus,
} from '../../core/models';
import { TaskApiService } from '../../core/task-api.service';
import { TaskCard } from './task-card';
import { TaskEditor } from './task-editor';

const PAGE_SIZE = 10;

@Component({
  selector: 'app-tasks-page',
  imports: [FormsModule, TaskCard, TaskEditor],
  templateUrl: './tasks-page.html',
  styleUrl: './tasks-page.scss',
})
export class TasksPage implements OnInit {
  private readonly api = inject(TaskApiService);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly auth = inject(AuthService);

  protected readonly statuses = TASK_STATUSES;
  protected readonly priorities = TASK_PRIORITIES;
  protected readonly labels = STATUS_LABELS;

  protected readonly page = signal<Paged<Task> | null>(null);
  protected readonly stats = signal<TaskStats | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);

  protected readonly status = signal<TaskStatus | ''>('');
  protected readonly priority = signal<TaskPriority | ''>('');
  protected readonly search = signal('');
  protected readonly pageNumber = signal(1);

  protected readonly editorOpen = signal(false);
  protected readonly editing = signal<Task | null>(null);

  protected readonly tasks = computed(() => this.page()?.items ?? []);
  protected readonly hasFilters = computed(() => !!(this.status() || this.priority() || this.search().trim()));
  protected readonly firstName = computed(() => this.auth.user()?.displayName.split(' ')[0] ?? '');

  private readonly search$ = new Subject<string>();

  ngOnInit(): void {
    this.search$
      .pipe(debounceTime(300), distinctUntilChanged(), takeUntilDestroyed(this.destroyRef))
      .subscribe((value) => {
        this.search.set(value);
        this.pageNumber.set(1);
        this.load();
      });

    this.load();
    this.loadStats();
  }

  protected onSearch(value: string): void {
    this.search$.next(value);
  }

  protected onFilterChange(): void {
    this.pageNumber.set(1);
    this.load();
  }

  protected filterByStatus(status: TaskStatus | ''): void {
    this.status.set(this.status() === status ? '' : status);
    this.onFilterChange();
  }

  protected clearFilters(): void {
    this.status.set('');
    this.priority.set('');
    this.search.set('');
    this.search$.next('');
    this.onFilterChange();
  }

  protected goTo(page: number): void {
    this.pageNumber.set(page);
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api
      .list({
        status: this.status(),
        priority: this.priority(),
        search: this.search(),
        page: this.pageNumber(),
        pageSize: PAGE_SIZE,
      })
      .subscribe({
        next: (page) => {
          if (page.items.length === 0 && page.totalCount > 0 && this.pageNumber() > 1) {
            this.goTo(Math.max(1, page.totalPages));
            return;
          }
          this.page.set(page);
          this.loading.set(false);
        },
        error: (e: unknown) => {
          this.error.set(describeError(e, 'Could not load your tasks.'));
          this.loading.set(false);
        },
      });
  }

  protected openCreate(): void {
    this.editing.set(null);
    this.editorOpen.set(true);
  }

  protected openEdit(task: Task): void {
    this.editing.set(task);
    this.editorOpen.set(true);
  }

  protected closeEditor(): void {
    this.editorOpen.set(false);
    this.editing.set(null);
  }

  protected onSaved(): void {
    this.load();
    this.loadStats();
  }

  protected onChanged(updated: Task): void {
    this.page.update((p) => (p ? { ...p, items: p.items.map((t) => (t.id === updated.id ? updated : t)) } : p));
    this.loadStats();
  }

  protected onRemove(task: Task): void {
    if (!confirm(`Delete "${task.title}"? This cannot be undone.`)) return;
    this.api.remove(task.id).subscribe({
      next: () => {
        this.load();
        this.loadStats();
      },
      error: (e: unknown) => this.error.set(describeError(e)),
    });
  }

  private loadStats(): void {
    this.api.stats().subscribe({ next: (s) => this.stats.set(s), error: () => undefined });
  }
}
