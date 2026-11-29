import { Component, ElementRef, afterNextRender, inject, input, output, signal, viewChild } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { concat, last, of, switchMap } from 'rxjs';
import { describeError } from '../../core/api-error';
import { TASK_PRIORITIES, Task, TaskInput, TaskSuggestion } from '../../core/models';
import { TaskApiService } from '../../core/task-api.service';
import { fromDateInputValue, toDateInputValue } from './task-dates';

@Component({
  selector: 'app-task-editor',
  imports: [ReactiveFormsModule],
  templateUrl: './task-editor.html',
  styleUrl: './task-editor.scss',
})
export class TaskEditor {
  private readonly api = inject(TaskApiService);
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');

  readonly task = input<Task | null>(null);
  readonly saved = output<Task>();
  readonly closed = output<void>();

  protected readonly priorities = TASK_PRIORITIES;
  protected readonly saving = signal(false);
  protected readonly analyzing = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly suggestion = signal<TaskSuggestion | null>(null);
  protected readonly selectedSubtasks = signal<ReadonlySet<string>>(new Set());

  protected readonly form = this.fb.group({
    title: ['', [Validators.required, Validators.maxLength(200)]],
    description: ['', [Validators.maxLength(4000)]],
    priority: this.fb.control<TaskInput['priority']>('Medium'),
    dueDate: [''],
  });

  constructor() {
    afterNextRender(() => {
      const t = this.task();
      if (t) {
        this.form.patchValue({
          title: t.title,
          description: t.description ?? '',
          priority: t.priority,
          dueDate: toDateInputValue(t.dueDateUtc),
        });
      }
      this.dialog().nativeElement.showModal();
    });
  }

  protected get isEdit(): boolean {
    return this.task() !== null;
  }

  protected close(): void {
    this.dialog().nativeElement.close();
    this.closed.emit();
  }

  protected suggest(): void {
    const { title, description, dueDate } = this.form.getRawValue();
    if (!title.trim()) {
      this.form.controls.title.markAsTouched();
      return;
    }

    this.analyzing.set(true);
    this.error.set(null);
    this.api.analyze(title.trim(), description.trim() || null, fromDateInputValue(dueDate)).subscribe({
      next: (s) => {
        this.analyzing.set(false);
        this.suggestion.set(s);
        this.selectedSubtasks.set(new Set(s.subtasks));
      },
      error: (e: unknown) => {
        this.analyzing.set(false);
        this.error.set(describeError(e, 'The AI assistant is unavailable right now.'));
      },
    });
  }

  protected applyPriority(): void {
    const s = this.suggestion();
    if (s) this.form.controls.priority.setValue(s.suggestedPriority);
  }

  protected toggleSubtask(title: string, checked: boolean): void {
    this.selectedSubtasks.update((current) => {
      const next = new Set(current);
      if (checked) next.add(title);
      else next.delete(title);
      return next;
    });
  }

  protected save(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const v = this.form.getRawValue();
    const input: TaskInput = {
      title: v.title.trim(),
      description: v.description.trim() || null,
      priority: v.priority,
      dueDateUtc: fromDateInputValue(v.dueDate),
    };

    const existing = this.task();
    const extraSubtasks = existing ? [] : (this.suggestion()?.subtasks ?? []).filter((s) => this.selectedSubtasks().has(s));

    this.saving.set(true);
    this.error.set(null);

    const save$ = existing ? this.api.update(existing.id, input) : this.api.create(input);
    save$
      .pipe(
        switchMap((task) =>
          extraSubtasks.length === 0
            ? of(task)
            : concat(...extraSubtasks.map((title) => this.api.addSubtask(task.id, title))).pipe(last()),
        ),
      )
      .subscribe({
        next: (task) => {
          this.saving.set(false);
          this.saved.emit(task);
          this.close();
        },
        error: (e: unknown) => {
          this.saving.set(false);
          this.error.set(describeError(e));
        },
      });
  }

  protected invalid(name: 'title' | 'description'): boolean {
    const c = this.form.controls[name];
    return c.invalid && (c.touched || c.dirty);
  }
}
