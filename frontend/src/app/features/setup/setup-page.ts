import { Component, ElementRef, computed, effect, inject, signal, untracked, viewChild } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Observable } from 'rxjs';
import { describeError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { FarmApi } from '../../core/farm-api.service';
import { plain } from '../../core/format';
import { I18n } from '../../core/i18n.service';
import { FarmContext } from '../../core/farm-context.service';
import { ProductionUnit, TeamMember, UNIT_TYPES, UnitType } from '../../core/models';
import { TPipe } from '../../core/t.pipe';
import { AlertSettingsForm, AlertSettingsValue } from '../notifications/alert-settings-form';

@Component({
  selector: 'app-setup-page',
  imports: [ReactiveFormsModule, TPipe, AlertSettingsForm],
  templateUrl: './setup-page.html',
  styleUrl: './setup-page.scss',
})
export class SetupPage {
  private readonly api = inject(FarmApi);
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly auth = inject(AuthService);
  protected readonly farm = inject(FarmContext);
  private readonly i18n = inject(I18n);
  protected readonly plain = plain;

  protected readonly unitTypes = UNIT_TYPES;
  protected readonly units = signal<ProductionUnit[]>([]);
  protected readonly team = signal<TeamMember[]>([]);
  protected readonly error = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly notice = signal<string | null>(null);
  protected readonly unitsLoading = signal(false);
  protected readonly alertMember = signal<TeamMember | null>(null);
  private readonly alertDialog = viewChild<ElementRef<HTMLDialogElement>>('alertDialog');

  protected readonly farmForm = this.fb.group({
    name: ['', [Validators.required, Validators.maxLength(120)]],
    location: ['', Validators.maxLength(200)],
  });

  protected readonly unitForm = this.fb.group({
    name: ['', [Validators.required, Validators.maxLength(100)]],
    type: ['Pond' as UnitType],
    area: [null as number | null, [Validators.min(0.001)]],
  });

  protected readonly memberForm = this.fb.group({
    displayName: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(100)]],
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required, Validators.minLength(8)]],
    role: ['Worker' as 'Manager' | 'Worker'],
  });

  protected readonly selectedFarm = this.farm.selected;
  protected readonly activeUnits = computed(() => this.units().filter((u) => !u.isArchived));

  constructor() {
    effect(() => {
      const id = this.farm.selected()?.id;
      untracked(() => this.loadUnits(id));
    });
    if (this.auth.isOwner()) this.loadTeam();
  }

  private loadUnits(farmId: string | undefined): void {
    if (!farmId) {
      this.units.set([]);
      return;
    }
    this.unitsLoading.set(true);
    this.api.units(farmId).subscribe({
      next: (u) => {
        this.units.set(u);
        this.unitsLoading.set(false);
      },
      error: (e) => {
        this.error.set(describeError(e));
        this.unitsLoading.set(false);
      },
    });
  }

  private loadTeam(): void {
    this.api.team().subscribe({ next: (t) => this.team.set(t), error: (e) => this.error.set(describeError(e)) });
  }

  protected addFarm(): void {
    if (this.farmForm.invalid) return this.farmForm.markAllAsTouched();
    const { name, location } = this.farmForm.getRawValue();
    this.run(this.api.createFarm(name.trim(), location.trim() || null), (created) => {
      this.farmForm.reset({ name: '', location: '' });
      this.farm.farms.update((f) => [...f, created]);
      this.farm.select(created.id);
    });
  }

  protected addUnit(): void {
    const farm = this.farm.selected();
    if (!farm) return;
    if (this.unitForm.invalid) return this.unitForm.markAllAsTouched();
    const { name, type, area } = this.unitForm.getRawValue();
    this.run(this.api.createUnit({ farmId: farm.id, name: name.trim(), type, area: area || null }), (created) => {
      this.unitForm.reset({ name: '', type, area: null });
      this.units.update((u) => [...u, created]);
    });
  }

  protected confirmArchive(unit: ProductionUnit): void {
    if (confirm(this.i18n.t('Archive {name}? It disappears from the lists but its history is kept.', { name: unit.name }))) this.archive(unit);
  }

  protected archive(unit: ProductionUnit): void {
    this.run(this.api.archiveUnit(unit.id), () =>
      this.units.update((all) => all.map((u) => (u.id === unit.id ? { ...u, isArchived: true } : u))),
    );
  }

  protected addMember(): void {
    if (this.memberForm.invalid) return this.memberForm.markAllAsTouched();
    const value = this.memberForm.getRawValue();
    this.run(this.api.addMember({ ...value, displayName: value.displayName.trim() }), (member) => {
      this.memberForm.reset({ displayName: '', email: '', password: '', role: value.role });
      this.team.update((t) => [...t, member]);
    });
  }

  protected openAlerts(member: TeamMember): void {
    this.alertMember.set(member);
    this.error.set(null);
    this.alertDialog()?.nativeElement.showModal();
  }

  protected closeAlerts(): void {
    this.alertDialog()?.nativeElement.close();
  }

  protected channelLabel(member: TeamMember): string {
    return member.alertChannel === 'Sms' ? 'SMS' : member.alertChannel === 'WhatsApp' ? 'WhatsApp' : 'Off';
  }

  protected saveAlerts(value: AlertSettingsValue): void {
    const member = this.alertMember();
    if (!member) return;
    this.run(this.api.setMemberAlerts(member.id, value), () => {
      this.team.update((t) => t.map((m) => (m.id === member.id ? { ...m, phone: value.phone, alertChannel: value.channel, alertLanguage: value.language } : m)));
      this.closeAlerts();
      this.notice.set(this.i18n.t('Alert settings saved for {name}.', { name: member.displayName }));
    });
  }

  protected resetPassword(member: TeamMember): void {
    const temp = prompt(this.i18n.t('Type a temporary password for {name} (at least 8 characters). They must change it when they sign in.', { name: member.displayName }));
    if (temp === null) return;
    if (temp.length < 8) {
      this.error.set('The temporary password must be at least 8 characters.');
      return;
    }
    this.run(this.api.resetMemberPassword(member.id, temp), () => this.notice.set(this.i18n.t('Password reset for {name}.', { name: member.displayName })));
  }

  protected removeFaceSignIn(member: TeamMember): void {
    if (!confirm(this.i18n.t('Remove every phone {name} signs in on with a face or fingerprint? They will also be signed out.', { name: member.displayName }))) return;
    this.run(this.api.removeMemberPasskeys(member.id), () => {
      this.notice.set(this.i18n.t('Face and fingerprint sign-in removed for {name}.', { name: member.displayName }));
      this.loadTeam();
    });
  }

  protected invalid(form: { controls: Record<string, { invalid: boolean; touched: boolean }> }, name: string): boolean {
    const c = form.controls[name];
    return c.invalid && c.touched;
  }

  private run<T>(request: Observable<T>, done: (value: T) => void): void {
    this.busy.set(true);
    this.error.set(null);
    request.subscribe({
      next: (value) => {
        done(value);
        this.busy.set(false);
      },
      error: (e: unknown) => {
        this.error.set(describeError(e));
        this.busy.set(false);
      },
    });
  }
}
