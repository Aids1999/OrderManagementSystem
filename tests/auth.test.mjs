import '@angular/compiler';
import { createEnvironmentInjector, runInInjectionContext } from '@angular/core';
import { HttpErrorResponse, HttpRequest, HttpResponse } from '@angular/common/http';
import { Router } from '@angular/router';
import { firstValueFrom, of, Subject, throwError } from 'rxjs';
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import test from 'node:test';
import { AuthService, authInterceptor } from '../dist/tests/services/auth.service.js';
import { API_URL, apiErrorMessage } from '../dist/tests/api.config.js';

// Ответы сервера задаём в тесте. Клиент и перехватчик берём из приложения.
function setup(t) {
  const user = { id: 1, name: 'Анна', email: 'anna@example.org', role: 'customer' };
  const http = { post: () => of({ user, token: randomUUID() }) };
  const auth = new AuthService(http);
  const routes = [];
  const router = { navigate: path => routes.push(path) };
  const injector = createEnvironmentInjector([
    { provide: AuthService, useValue: auth },
    { provide: Router, useValue: router }
  ]);
  t.after(() => injector.destroy());

  function send(url, next) {
    const request = new HttpRequest('GET', url);
    return runInInjectionContext(injector, () => firstValueFrom(authInterceptor(request, next)));
  }

  async function header(url) {
    const response = await send(url, request =>
      of(new HttpResponse({ body: request.headers.get('Authorization') })));
    return response.body;
  }

  const login = () => auth.login(user.email, randomUUID());
  return { auth, login, routes, send, header };
}

const orders = API_URL + '/orders';

test('Токен появляется после входа и исчезает после выхода', async t => {
  const { auth, login, header } = setup(t);
  assert.equal(await header(orders), null);
  await login();
  assert.ok(auth.token);
  assert.equal(await header(orders), 'Bearer ' + auth.token);
  auth.logout();
  assert.equal(auth.currentUser, null);
  assert.equal(await header(orders), null);
});

test('Запросы на другой сайт, вход и регистрацию идут без токена', async t => {
  const { login, header } = setup(t);
  await login();
  assert.equal(await header('https://example.org/api/orders'), null);
  assert.equal(await header(API_URL + '/auth/login'), null);
  assert.equal(await header(API_URL + '/auth/register'), null);
});

test('При 401 клиент возвращает пользователя на страницу входа', async t => {
  const { auth, login, send, routes } = setup(t);
  await login();
  const expired = new HttpErrorResponse({ status: 401 });
  await assert.rejects(send(orders, () => throwError(() => expired)));
  assert.equal(auth.token, null);
  assert.deepEqual(routes, [['/login']]);
});

test('При 403 клиент объясняет отказ и сохраняет сессию', async t => {
  const { auth, login, send, routes } = setup(t);
  await login();
  const token = auth.token;
  const denied = new HttpErrorResponse({ status: 403 });
  await assert.rejects(send(orders, () => throwError(() => denied)));
  assert.equal(apiErrorMessage(denied), 'У вас нет прав на это действие');
  assert.equal(auth.token, token);
  assert.deepEqual(routes, []);
});

test('Запоздалый 401 от предыдущего пользователя не прерывает новый вход', async t => {
  const { auth, login, send } = setup(t);
  await login();
  const response = new Subject();
  const pending = send(orders, () => response);
  auth.logout();
  await login();
  const newToken = auth.token;
  response.error(new HttpErrorResponse({ status: 401 }));
  await assert.rejects(pending);
  assert.equal(auth.token, newToken);
});
