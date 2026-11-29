import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Observable } from 'rxjs';
import { describeError } from '../../core/api-error';
import { STATUS_LABELS, TASK_STATUSES, Task, TaskStatus } from '../../core/models';
import { TaskApiService } from '../../core/task-api.service';
import { isOverdue } from './task-dates';

@Component({
  selector: 'app-task-card',
  imports: [DatePipe, FormsModule],
  templateUrl: './task-card.html',
  styleUrl: './task-card.scss',
})
export class TaskCard {
  private readonly api = inject(TaskApiService);

  readonly task = input.required<Task>();
  readonly changed = output<Task>();
  readonly edit = output<Task>();
  readonly remove = output<Task>();

  protected readonly statuses = TASK_STATUSES;
  protected readonly labels = STATUS_LABELS;

  protected readonly expanded = signal(false);
  protected readonly busy = signal(false);
  protected readonly aiBusy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<string | null>(null);
  protected newSubtask = '';

  protected readonly overdue = computed(() => isOverdue(this.task().dueDateUtc, this.task().status === 'Done'));
  protected readonly progress = computed(() => {
    const subs = this.task().subtasks;
    return { done: subs.filter((s) => s.isDone).length, total: subs.length };
  });

  protected toggleExpanded(): void {
    this.expanded.update((v) => !v);
  }

  protected setStatus(status: TaskStatus): void {
    this.run(this.api.changeStatus(this.task().id, status));
  }

  protected toggleSubtask(id: string, isDone: boolean): void {
    this.run(this.api.toggleSubtask(this.task().id, id, isDone));
  }

  protected removeSubtask(id: string): void {
    this.run(this.api.removeSubtask(this.task().id, id));
  }

  protected addSubtask(): void {
    const title = this.newSubtask.trim();
    if (!title) return;
    this.run(this.api.addSubtask(this.task().id, title), () => (this.newSubtask = ''));
  }

  protected aiBreakdown(): void {
    this.aiBusy.set(true);
    this.error.set(null);
    this.notice.set(null);
    this.api.breakdown(this.task().id).subscribe({
      next: (result) => {
        this.aiBusy.set(false);
        this.expanded.set(true);
        this.notice.set(
          result.addedSubtasks > 0
            ? `AI added ${result.addedSubtasks} subtask${result.addedSubtasks === 1 ? '' : 's'}.`
            : 'No new subtasks to add: the existing plan already covers it.',
        );
        this.changed.emit(result.task);
      },
      error: (e: unknown) => {
        this.aiBusy.set(false);
        this.error.set(describeError(e, 'The AI assistant is unavailable right now.'));
      },
    });
  }

  private run(request$: Observable<Task>, onDone?: () => void): void {
    this.busy.set(true);
    this.error.set(null);
    request$.subscribe({
      next: (task) => {
        this.busy.set(false);
        onDone?.();
        this.changed.emit(task);
      },
      error: (e: unknown) => {
        this.busy.set(false);
        this.error.set(describeError(e));
      },
    });
  }
}
