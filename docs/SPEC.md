# Лакмус — спецификация (курсовой проект)

Салон красоты «Лакмус». Десктопное приложение: C# / .NET 10 / WPF (MVVM, CommunityToolkit.Mvvm) / EF Core 10 / MS SQL Server (Express).
Архитектура: двухуровневая «клиент–сервер» (WPF-клиент ↔ БД MSSQL через EF Core).

## Структура решения
```
Lakmus.sln
Lakmus.App/            WPF-приложение (net10.0-windows)
  Data/                сущности EF (Entities/*.cs), LakmusDbContext, SeedData
  Services/            Contracts.cs (ГОТОВ, не менять без согласования) + реализации *Service.cs, PasswordHasher, Session
  ViewModels/          ViewModel'и (только через интерфейсы из Contracts.cs)
  Views/               XAML-окна и UserControl'ы
  Themes/              Colors.xaml, Typography.xaml, Controls.xaml (стили)
Lakmus.Tests/          xunit + EF InMemory (только тесты на чистую логику)
docs/                  SPEC.md, sql/seed.sql
```

## БД (уже создана: `Server=.\SQLEXPRESS;Database=Lakmus;Trusted_Connection=True;TrustServerCertificate=True`)
Таблицы: Role, User, Master(UserId UNIQUE), MasterService(MasterId, ServiceId), ServiceCategory, Service,
AppointmentStatus, WorkShift(MasterId, WorkDate, Start/EndTime; UQ(MasterId, WorkDate); UQ(WorkShiftId, MasterId)),
Appointment(ClientId→User, MasterId, ServiceId, StatusId, StartTime, CreatedAt, WorkShiftId; FK(WorkShiftId, MasterId)→WorkShift).
Телефон: `+7` и 10 цифр (CHECK). PasswordHash nvarchar(255).
Роли: «Клиент», «Мастер», «Администратор». Статусы: «Подтверждена», «Завершена», «Отменена».
Эталон схемы: `C:\Users\pavlo\Downloads\download.sql` (UTF-16).

## Роли и права
- Гость (не вошёл): главная, услуги с ценой и длительностью, мастера, свободные слоты (просмотр), вход/регистрация.
- Клиент: + запись на услугу, «Мои записи», перенос и отмена своей записи, профиль.
- Мастер: свой график и записи на день, отметка «услуга оказана».
- Администратор: всё: календарь/записи, услуги (справочник), сотрудники и смены, клиенты и история, учётки.

## Пароли
PBKDF2 (Rfc2898DeriveBytes, SHA256, 100 000 итераций), формат хранения `v1.<iter>.<saltBase64>.<hashBase64>`.

## Дизайн
Макеты: `C:\Users\pavlo\AppData\Local\Temp\claude\cef2f33d948ba0e9\17989f7c-3884-403e-8065-6e46a3a816e0\images\1.png … 5.png`
1 — главная (гость), 2 — обзор админа (расписание по мастерам, статистика), 3 — сотрудники, 4 — услуги, 5 — «Мои записи» клиента + диалог переноса.
Палитра: фон #F6E5E7; акцент (активные действия) #E69B97; вторичный #EFC0BC; успех (шалфей) #A0AB89; текст/иконки #828C6A / тёмно-зелёный; карточки белые.
Шрифты: Segoe UI (основной), заголовки — Cormorant Garamond/Georgia как запасной (на главной в макете засечный).
Недостающие экраны (вход, регистрация, запись на услугу, график мастера, клиенты, смены) рисуются в том же стиле.
