import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { AuthPage } from './auth-page';

describe('AuthPage', () => {
  let fixture: ComponentFixture<AuthPage>;

  beforeEach(async () => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    fixture = TestBed.createComponent(AuthPage);
    await fixture.whenStable();
  });

  const el = () => fixture.nativeElement as HTMLElement;

  it('does not submit an invalid form and shows validation messages', async () => {
    el().querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    await fixture.whenStable();

    TestBed.inject(HttpTestingController).expectNone('/api/v1/auth/login');
    expect(el().textContent).toContain('Enter a valid email address.');
  });

  it('asks for a business and a name only in register mode', async () => {
    expect(el().querySelector('#displayName')).toBeNull();
    expect(el().querySelector('#businessName')).toBeNull();
    fixture.componentRef.setInput('mode', 'register');
    await fixture.whenStable();
    expect(el().querySelector('#displayName')).not.toBeNull();
    expect(el().querySelector('#businessName')).not.toBeNull();
  });

  it('shows the server error when login fails', async () => {
    const ctrl = TestBed.inject(HttpTestingController);
    const email = el().querySelector<HTMLInputElement>('#email')!;
    const password = el().querySelector<HTMLInputElement>('#password')!;
    email.value = 'a@b.co';
    email.dispatchEvent(new Event('input'));
    password.value = 'password1';
    password.dispatchEvent(new Event('input'));

    el().querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    ctrl.expectOne('/api/v1/auth/login').flush({ detail: 'Invalid email or password.' }, { status: 401, statusText: 'Unauthorized' });
    await fixture.whenStable();

    expect(el().querySelector('[role=alert]')?.textContent).toContain('Invalid email or password.');
  });
});
