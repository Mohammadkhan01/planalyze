import { Component, DestroyRef, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { describeError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { FarmApi } from '../../core/farm-api.service';
import { FarmContext } from '../../core/farm-context.service';
import { digits, longDate, plain, timeOfDay, toIso, today } from '../../core/format';
import { I18n } from '../../core/i18n.service';
import { RoutineDay, RoutineHistoryPoint, RoutineItem, RoutineTask, isQueued } from '../../core/models';
import { AlertsPanel } from '../../shared/alerts-panel';
import { QuickActions } from '../../shared/quick-actions';
import { TPipe } from '../../core/t.pipe';

type Which = 'today' | 'yesterday';

@Component({
  selector: 'app-routine-page',
  imports: [ReactiveFormsModule, TPipe, AlertsPanel, QuickActions],
  templateUrl: './routine-page.html',
  styleUrl: './routine-page.scss',
})
export class RoutinePage {
  private readonly api = inject(FarmApi);
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly farm = inject(FarmContext);
  protected readonly auth = inject(AuthService);
  protected readonly i18n = inject(I18n);

  protected readonly digits = digits;
  protected readonly plain = plain;
  protected readonly longDate = longDate;
  protected readonly timeOfDay = timeOfDay;

  protected readonly which = signal<Which>('today');
  protected readonly day = signal<RoutineDay | null>(null);
  protected readonly tasks = signal<RoutineTask[]>([]);
  protected readonly history = signal<RoutineHistoryPoint[]>([]);
  protected readonly loading = signal(false);
  protected readonly busyTask = signal<string | null>(null);
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly editing = signal<RoutineTask | null>(null);
  protected readonly manageOpen = signal(false);
  protected readonly formError = signal<string | null>(null);
  private readonly clock = signal(new Date());

  protected readonly dateIso = computed(() => {
    const now = new Date();
    return this.which() === 'today' ? today() : toIso(new Date(now.getFullYear(), now.getMonth(), now.getDate() - 1));
  });

  protected readonly allDone = computed(() => {
    const d = this.day();
    return d !== null && d.total > 0 && d.done === d.total;
  });

  protected readonly percent = computed(() => {
    const d = this.day();
    return d && d.total > 0 ? Math.round((d.done / d.total) * 100) : 0;
  });

  /** The task whose time slot contains the current time, only while looking at today. */
  protected readonly currentTaskId = computed(() => {
    const d = this.day();
    if (!d || this.which() !== 'today') return null;
    const now = this.clock();
    const minutes = now.getHours() * 60 + now.getMinutes();
    const toMinutes = (t: string) => Number(t.slice(0, 2)) * 60 + Number(t.slice(3, 5));
    return d.items.find((i) => toMinutes(i.start) <= minutes && minutes < toMinutes(i.end))?.taskId ?? null;
  });

  protected readonly taskForm = this.fb.group({
    title: ['', [Validators.required, Validators.maxLength(120)]],
    start: ['06:00', Validators.required],
    end: ['07:00', Validators.required],
  });

  constructor() {
    effect(() => {
      const id = this.farm.selected()?.id;
      this.which();
      untracked(() => this.load(id));
    });
    const tick = setInterval(() => this.clock.set(new Date()), 60_000);
    inject(DestroyRef).onDestroy(() => clearInterval(tick));
  }

  protected choose(which: Which): void {
    this.which.set(which);
  }

  protected toggle(item: RoutineItem): void {
    const farmId = this.farm.selected()?.id;
    if (!farmId || this.busyTask()) return;
    const next = !item.done;
    this.busyTask.set(item.taskId);
    this.error.set(null);
    this.api.setTaskDone(item.taskId, this.dateIso(), next).subscribe({
      next: (result) => {
        this.day.update((d) => {
          if (!d) return d;
          const items = d.items.map((i) => {
            if (i.taskId !== item.taskId) return i;
            return isQueued(result) ? { ...i, done: next } : result;
          });
          return { ...d, items, done: items.filter((i) => i.done).length };
        });
        this.busyTask.set(null);
        if (!isQueued(result) && this.auth.canSeeFinance()) this.loadHistory(farmId);
      },
      error: (e) => {
        this.error.set(describeError(e));
        this.busyTask.set(null);
      },
    });
  }

  protected startEdit(task: RoutineTask | null): void {
    this.editing.set(task);
    this.formError.set(null);
    this.taskForm.reset(task ? { title: task.title, start: task.start, end: task.end } : { title: '', start: '06:00', end: '07:00' });
    this.manageOpen.set(true);
  }

  protected cancelEdit(): void {
    this.editing.set(null);
    this.formError.set(null);
    this.taskForm.reset({ title: '', start: '06:00', end: '07:00' });
  }

  protected saveTask(): void {
    const farmId = this.farm.selected()?.id;
    if (!farmId) return;
    if (this.taskForm.invalid) return this.taskForm.markAllAsTouched();
    const v = this.taskForm.getRawValue();
    if (v.end <= v.start) {
      this.formError.set('The end time must be after the start time.');
      return;
    }
    this.saving.set(true);
    this.error.set(null);
    this.formError.set(null);
    const current = this.editing();
    const request = current
      ? this.api.updateRoutineTask(current.id, { title: v.title.trim(), start: v.start, end: v.end })
      : this.api.addRoutineTask({ farmId, title: v.title.trim(), start: v.start, end: v.end });
    request.subscribe({
      next: () => {
        this.saving.set(false);
        this.cancelEdit();
        this.load(farmId);
      },
      error: (e) => {
        this.formError.set(describeError(e));
        this.saving.set(false);
      },
    });
  }

  protected remove(task: RoutineTask): void {
    if (!confirm(this.i18n.t('Remove "{name}" from the daily routine? Past days keep their ticks.', { name: task.title }))) return;
    this.api.removeRoutineTask(task.id).subscribe({
      next: () => this.load(this.farm.selected()?.id),
      error: (e) => this.error.set(describeError(e)),
    });
  }

  protected createStarter(): void {
    const farmId = this.farm.selected()?.id;
    if (!farmId) return;
    this.saving.set(true);
    this.api.createStarterRoutine(farmId).subscribe({
      next: () => {
        this.saving.set(false);
        this.load(farmId);
      },
      error: (e) => {
        this.error.set(describeError(e));
        this.saving.set(false);
      },
    });
  }

  protected barHeight(p: RoutineHistoryPoint): number {
    return p.total === 0 ? 0 : Math.round((p.done / p.total) * 100);
  }

  private load(farmId: string | undefined): void {
    if (!farmId) {
      this.day.set(null);
      this.tasks.set([]);
      return;
    }
    this.loading.set(true);
    this.error.set(null);
    this.api.routineDay(farmId, this.dateIso()).subscribe({
      next: (d) => {
        this.day.set(d);
        this.loading.set(false);
      },
      error: (e) => {
        this.error.set(describeError(e));
        this.loading.set(false);
      },
    });
    if (this.auth.canSeeFinance()) {
      this.api.routineTasks(farmId).subscribe({ next: (t) => this.tasks.set(t) });
      this.loadHistory(farmId);
    }
  }

  private loadHistory(farmId: string): void {
    this.api.routineHistory(farmId, 7).subscribe({ next: (h) => this.history.set(h) });
  }
}
