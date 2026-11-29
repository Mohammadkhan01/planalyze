import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth.service';
import { ENTERPRISE_GROUPS } from '../../core/enterprises';
import { FarmApi } from '../../core/farm-api.service';
import { FarmContext } from '../../core/farm-context.service';
import { statusClass, statusLabel, taka } from '../../core/format';
import { CycleOutlook, EnterpriseType } from '../../core/models';
import { TPipe } from '../../core/t.pipe';

@Component({
  selector: 'app-activity-index-page',
  imports: [RouterLink, TPipe],
  templateUrl: './activity-index-page.html',
  styleUrl: './activity-index-page.scss',
})
export class ActivityIndexPage {
  private readonly api = inject(FarmApi);
  protected readonly auth = inject(AuthService);
  protected readonly farm = inject(FarmContext);

  protected readonly taka = taka;
  protected readonly groups = ENTERPRISE_GROUPS;
  protected readonly outlook = signal<CycleOutlook[]>([]);

  protected readonly byType = computed(() => {
    const map = new Map<EnterpriseType, { running: number; profit: number; worst: CycleOutlook | null }>();
    for (const c of this.farm.cycles().filter((x) => x.status === 'Active')) {
      const entry = map.get(c.enterprise) ?? { running: 0, profit: 0, worst: null };
      entry.running += 1;
      map.set(c.enterprise, entry);
    }
    for (const r of this.outlook()) {
      const entry = map.get(r.enterprise);
      if (!entry) continue;
      entry.profit += r.profitToDate;
      if (r.status === 'AtRisk') entry.worst = r;
    }
    return map;
  });

  constructor() {
    effect(() => {
      const id = this.farm.selected()?.id;
      untracked(() => {
        if (!id || !this.auth.canSeeFinance()) return this.outlook.set([]);
        this.api.dailyOperations(id).subscribe({ next: (o) => this.outlook.set(o.cycles) });
      });
    });
  }

  protected stat(type: EnterpriseType) {
    return this.byType().get(type) ?? { running: 0, profit: 0, worst: null };
  }

  protected statusLabel = statusLabel;
  protected statusClass = statusClass;
}
