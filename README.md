# Система учёта заказов

Заказчик публикует задание, исполнитель берёт его в работу и завершает. Клиент написан на Angular, сервер на ASP.NET Core. Для запуска нужны .NET 10 SDK, Node.js 24 с npm и PostgreSQL 16 с psql.

## Подготовка базы

Из корня проекта в PowerShell 7.4 укажите параметры локального сервера. Пароль вводится в скрытом поле. Не записывайте его в файлы проекта.

```powershell
$env:PGHOST = '127.0.0.1'
$env:PGUSER = 'postgres'
$env:PGPASSWORD = Read-Host 'Пароль PostgreSQL' -MaskInput
$env:ConnectionStrings__Orders = 'Host=127.0.0.1;Database=orders;Username=postgres'
```

Выполните один раз на пустой базе. Первый скрипт создаёт базу, второй создаёт в ней таблицы.

```powershell
psql -d postgres -v ON_ERROR_STOP=1 -f db/01_database.sql
psql -d orders -v ON_ERROR_STOP=1 -f db/02_schema.sql
```

## Запуск

В том же окне задайте ключ подписи, затем один раз создайте исполнителя. При перезапуске в этом окне достаточно последней команды. Для второго исполнителя укажите другой email. Через сайт регистрируются только заказчики.

```powershell
# Новый ключ завершает старые сессии, пользователи и заказы остаются в БД.
$env:JwtKey = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
$env:ExecutorEmail = Read-Host 'Почта исполнителя'
$env:ExecutorPassword = Read-Host 'Пароль исполнителя (8–100 символов)' -MaskInput
dotnet run --project backend/OrderManagement.Api -- --add-executor
Remove-Item Env:ExecutorPassword
dotnet run --project backend/OrderManagement.Api
```

В другом окне из корня проекта выполните `npm ci`, затем `npm start`. Откройте [клиент](http://localhost:4200). [Swagger](http://localhost:3000/swagger) доступен в режиме разработки. HTTP здесь используется только на localhost.

## Лабораторная № 4. PostgreSQL

[Создание БД](db/01_database.sql) · [Таблицы](db/02_schema.sql) · [Подключение](backend/OrderManagement.Api/Program.cs)

```mermaid
erDiagram
    users ||--o{ orders : "заказывает"
    users o|--o{ orders : "исполняет"
    users {
        int id PK
        varchar name
        varchar email UK
        text password_hash
        varchar role
    }
    orders {
        int id PK
        int customer_id FK
        int executor_id FK
        varchar title
        varchar description
        date deadline
        decimal price
        varchar status
    }
```

В таблице пользователей почта уникальна. Имя и почта зависят от пользователя, поэтому в заказе хранятся только ссылки на людей. Если исполнитель поменяет имя, достаточно обновить одну строку в `users`. Стоимость, срок и статус относятся к конкретному заказу. Так в обеих таблицах соблюдается 3НФ.

* [SQL для пользователей](backend/OrderManagement.Api/Infrastructure/SqlUserRepository.cs). При регистрации имя и почта передаются отдельными параметрами. Сервер сохраняет хеш с солью. При изменении профиля обновляет только имя и почту.
* [EF Core для заказов](backend/OrderManagement.Api/Infrastructure/EfOrderRepository.cs). Фильтр применяется до разбиения по страницам. При сохранении EF сверяет версию строки `xmin`. Если заказ уже занят другим исполнителем, изменения второго запроса отклоняются с кодом 409.

### Как проверить сохранение

1. Зарегистрируйтесь как заказчик, создайте заказ и измените его цену.
2. Перезапустите API и войдите повторно. Проверьте цену и номер заказа.
3. Войдите исполнителем, нажмите «Принять», затем «Завершить». В профиле измените имя.
4. Войдите заказчиком и отберите выполненные заказы. Сравните результат со строкой в PostgreSQL.

```sql
SELECT o.id, o.title, o.price, o.status, c.name AS customer, e.name AS executor
FROM orders o
JOIN users c ON c.id = o.customer_id
LEFT JOIN users e ON e.id = o.executor_id
ORDER BY o.id DESC;
```

## Лабораторная № 5. Вход и права

Структура таблиц из № 4 уже содержит роли и хеши. Пересоздавать базу и заводить пользователей заново не нужно.

| Действие | Заказчик | Исполнитель |
| --- | --- | --- |
| Просмотр и изменение профиля | Только свой | Только свой |
| Список и карточка | Свои заказы | Свободные и принятые им |
| Создать | Да | Нет |
| Изменить или удалить | Только свой новый | Нет |
| Принять | Нет | Только свободный |
| Завершить | Нет | Только взятый им в работу |

**Как проходит запрос**

1. [AuthService](backend/OrderManagement.Api/Application/Services/AuthService.cs) проверяет хеш пароля. При открытой регистрации создаётся заказчик. Добавлять исполнителей может только тот, у кого есть доступ к консоли сервера.
2. [TokenService](backend/OrderManagement.Api/Application/Services/TokenService.cs) подписывает JWT на 30 минут. В нём `sub` обозначает номер пользователя, а `role` его роль.
3. [Angular](src/app/services/auth.service.ts) держит токен в памяти и добавляет заголовок `Authorization: Bearer …` к запросам своего API. Выход или обновление страницы очищает сессию в браузере. Уже выданный токен остаётся действительным до истечения срока.
4. [Сервер](backend/OrderManagement.Api/Program.cs) проверяет подпись и срок. Публичны вход, регистрация и проверка работоспособности. [Контроллер](backend/OrderManagement.Api/Controllers/OrdersController.cs) проверяет роль, а [сервис](backend/OrderManagement.Api/Application/Services/OrderService.cs) проверяет владельца конкретного заказа.

**Проверка прав**. Вызовите `GET /api/orders` без входа и получите 401. Войдите заказчиком и создайте заказ. Другой заказчик при обращении по тому же номеру получит 403. Исполнитель увидит новый заказ и сможет его принять. После этого второй исполнитель не увидит заказ и не сможет его завершить. Эти сценарии есть в [тестах API](backend/OrderManagement.Tests/ApiTests.cs).

## Тесты

В окне с параметрами PostgreSQL один раз создайте базу для тестов. У каждого интеграционного теста своя временная схема.

```powershell
psql -d postgres -c 'CREATE DATABASE orders_test'
$env:ORDERS_TEST_DB = 'Host=127.0.0.1;Database=orders_test;Username=postgres'
dotnet test backend/OrderManagement.sln
npm run build
```

## Лабораторная № 6. GitHub Actions

При push [unit.yml](.github/workflows/unit.yml) запускает быстрые тесты. При открытии или обновлении PR [check.yml](.github/workflows/check.yml) вызывает тот же набор и добавляет ещё две задачи. Вкладка Actions показывает результат каждой отдельно.

| Проверка | Какую ошибку обнаружит |
| --- | --- |
| [Правила заказов](backend/OrderManagement.Tests/OrderTests.cs) | Неверная цена или дата, попытка завершить чужой заказ |
| [Список заказов](tests/orders.test.mjs) | Пустая страница после принятия заказа или показ результатов старого фильтра |
| [Сессия Angular](tests/auth.test.mjs) | Потеря токена при 403, передача его на чужой сайт или выход из новой сессии из-за старого ответа |
| Сборка Angular | Ошибки TypeScript или привязки полей в HTML |
| [API и PostgreSQL](backend/OrderManagement.Tests/ApiTests.cs) | Ошибки схемы, работы репозиториев и прав доступа |

Для проверки API [скрипт](.github/scripts/start-postgres.sh) запускает PostgreSQL 16 с новым паролем, скрывает его в журнале и проверяет подключение запросом `SELECT 1`. После проверки контейнер удаляется. База на компьютере разработчика не используется. Автоматической публикации сайта нет.

Для повтора локально выполните `npm ci`, затем в окне с параметрами тестовой БД запустите команды из корня проекта.

```powershell
dotnet test backend/OrderManagement.sln -c Release --filter "Category!=PostgreSQL" -- RunConfiguration.TreatNoTestsAsError=true
npm test
npm run build -- --configuration production
dotnet test backend/OrderManagement.sln -c Release --filter "Category=PostgreSQL" -- RunConfiguration.TreatNoTestsAsError=true
```
