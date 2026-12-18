import { HttpErrorResponse } from '@angular/common/http';

export const API_URL = 'http://localhost:3000/api';

export function apiErrorMessage(error: unknown): string {
  if (error instanceof HttpErrorResponse && error.status === 403) {
    return 'У вас нет прав на это действие';
  }
  if (error instanceof HttpErrorResponse && typeof error.error?.message === 'string') {
    return error.error.message;
  }
  if (error instanceof HttpErrorResponse && error.status !== 0) {
    return 'Не удалось выполнить запрос. Проверьте данные и повторите попытку.';
  }
  return 'Не удалось связаться с сервером';
}
