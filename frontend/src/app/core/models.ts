export type TaskStatus = 'Todo' | 'InProgress' | 'Done';
export type TaskPriority = 'Low' | 'Medium' | 'High' | 'Urgent';

export const TASK_STATUSES: readonly TaskStatus[] = ['Todo', 'InProgress', 'Done'];
export const TASK_PRIORITIES: readonly TaskPriority[] = ['Low', 'Medium', 'High', 'Urgent'];

export const STATUS_LABELS: Record<TaskStatus, string> = {
  Todo: 'To do',
  InProgress: 'In progress',
  Done: 'Done',
};

export interface User {
  id: string;
  email: string;
  displayName: string;
}

export interface AuthResponse {
  accessToken: string;
  expiresAtUtc: string;
  user: User;
}

export interface Subtask {
  id: string;
  title: string;
  isDone: boolean;
}

export interface Task {
  id: string;
  title: string;
  description: string | null;
  status: TaskStatus;
  priority: TaskPriority;
  dueDateUtc: string | null;
  aiSummary: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
  subtasks: Subtask[];
}

export interface TaskInput {
  title: string;
  description: string | null;
  priority: TaskPriority;
  dueDateUtc: string | null;
}

export interface TaskQuery {
  status?: TaskStatus | '';
  priority?: TaskPriority | '';
  search?: string;
  page?: number;
  pageSize?: number;
}

export interface Paged<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface TaskStats {
  todo: number;
  inProgress: number;
  done: number;
  overdue: number;
}

export interface TaskSuggestion {
  summary: string;
  suggestedPriority: TaskPriority;
  subtasks: string[];
  provider: string;
}

export interface BreakdownResult {
  task: Task;
  suggestion: TaskSuggestion;
  addedSubtasks: number;
}

export interface ApiProblem {
  title?: string;
  detail?: string;
  status?: number;
  errors?: Record<string, string[]>;
}
