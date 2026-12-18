import { HttpClient, HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom, tap } from 'rxjs';
import { API_URL } from '../api.config.js';
import { User } from '../models';

interface Session {
  user: User;
  token: string;
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  // Сессия живёт в памяти вкладки. После перезагрузки нужно войти снова.
  private session: Session | null = null;

  constructor(private http: HttpClient) {}

  get currentUser(): User | null {
    return this.session?.user ?? null;
  }

  get token(): string | null {
    return this.session?.token ?? null;
  }

  async login(email: string, password: string): Promise<void> {
    this.session = await firstValueFrom(
      this.http.post<Session>(`${API_URL}/auth/login`, { email, password })
    );
  }

  async register(name: string, email: string, password: string): Promise<void> {
    this.session = await firstValueFrom(
      this.http.post<Session>(`${API_URL}/auth/register`, { name, email, password })
    );
  }

  async updateProfile(name: string, email: string): Promise<void> {
    const session = this.session;
    if (!session) {
      throw new Error('Войдите в систему');
    }

    // Запоздалый ответ меняет только ту сессию, из которой отправили запрос.
    session.user = await firstValueFrom(
      this.http.put<User>(`${API_URL}/profile`, { name, email })
    );
  }

  logout(): void {
    this.session = null;
  }
}

export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const token = auth.token;

  // На чужие сайты и на форму входа токен не отправляем.
  if (!token || !request.url.startsWith(API_URL + '/') || request.url.startsWith(API_URL + '/auth/')) {
    return next(request);
  }

  const signed = request.clone({ setHeaders: { Authorization: 'Bearer ' + token } });
  return next(signed).pipe(tap({
    error: (error: HttpErrorResponse) => {
      // Ошибка старого запроса не должна завершить новую сессию.
      if (error.status === 401 && auth.token === token) {
        auth.logout();
        void router.navigate(['/login'], { queryParams: { expired: 1 } });
      }
    }
  }));
};
