import { HttpErrorResponse } from '@angular/common/http';
import { ApiProblem } from './models';

export function describeError(error: unknown, fallback = 'Something went wrong. Please try again.'): string {
  if (!(error instanceof HttpErrorResponse)) return fallback;

  if (error.status === 0) return 'Cannot reach the server. Check your connection and try again.';
  if (error.status === 429) return 'Too many requests. Please wait a moment and try again.';

  const problem = error.error as ApiProblem | null;
  const first = problem?.errors ? Object.values(problem.errors).flat()[0] : undefined;
  return first ?? problem?.detail ?? problem?.title ?? fallback;
}
