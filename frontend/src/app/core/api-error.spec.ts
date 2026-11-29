import { HttpErrorResponse } from '@angular/common/http';
import { describeError } from './api-error';

describe('describeError', () => {
  it('prefers the first validation message', () => {
    const e = new HttpErrorResponse({ status: 400, error: { errors: { Title: ['Title is required.'] }, title: 'Bad' } });
    expect(describeError(e)).toBe('Title is required.');
  });

  it('falls back to problem detail', () => {
    const e = new HttpErrorResponse({ status: 409, error: { detail: 'Email already exists.' } });
    expect(describeError(e)).toBe('Email already exists.');
  });

  it('explains network failures and rate limits', () => {
    expect(describeError(new HttpErrorResponse({ status: 0 }))).toContain('Cannot reach the server');
    expect(describeError(new HttpErrorResponse({ status: 429 }))).toContain('Too many requests');
  });

  it('uses the fallback for unknown errors', () => {
    expect(describeError(new Error('x'), 'fallback')).toBe('fallback');
  });
});
