# Система учёта заказов

Заказчик публикует задание, исполнитель берёт его в работу и завершает. Клиент написан на Angular, сервер на ASP.NET Core. Для запуска нужны .NET 10 SDK, Node.js 24 с npm и PostgreSQL 16 с psql.

## Подготовка базы

Из корня проекта в PowerShell 7 укажите параметры локального сервера. Пароль вводится в скрытом поле. Не записывайте его в файлы проекта.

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

В том же окне создайте исполнителя один раз. Для второго исполнителя укажите другой email. Через сайт регистрируются только заказчики.

```powershell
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

Сейчас API получает идентификатор пользователя от клиента. Этот промежуточный вариант предназначен только для локального показа работы с базой. В следующей лабораторной появится проверка личности.

## Тесты

В окне с параметрами PostgreSQL один раз создайте базу для тестов. У каждого интеграционного теста своя временная схема.

```powershell
psql -d postgres -c 'CREATE DATABASE orders_test'
$env:ORDERS_TEST_DB = 'Host=127.0.0.1;Database=orders_test;Username=postgres'
dotnet test backend/OrderManagement.sln
npm run build
```
