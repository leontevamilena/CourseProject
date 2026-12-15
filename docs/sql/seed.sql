/* ============================================================
   Лакмус: тестовые данные (идемпотентный скрипт).
   Запуск:
     sqlcmd -S 'np:\\.\pipe\MSSQL$SQLEXPRESS\sql\query' -E -C -d Lakmus -i docs\sql\seed.sql
   Пароль всех тестовых пользователей: Lakmus2026!
   Смены: 14 дней от текущей даты (+ 7 прошлых дней для завершённых записей).
   ============================================================ */
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Today date = CAST(GETDATE() AS date);

BEGIN TRANSACTION;

/* ---------- Роли ---------- */
IF NOT EXISTS (SELECT 1 FROM dbo.[Role] WHERE Name = N'Клиент')
    INSERT INTO dbo.[Role] (Name) VALUES (N'Клиент');
IF NOT EXISTS (SELECT 1 FROM dbo.[Role] WHERE Name = N'Мастер')
    INSERT INTO dbo.[Role] (Name) VALUES (N'Мастер');
IF NOT EXISTS (SELECT 1 FROM dbo.[Role] WHERE Name = N'Администратор')
    INSERT INTO dbo.[Role] (Name) VALUES (N'Администратор');

/* ---------- Статусы записей ---------- */
IF NOT EXISTS (SELECT 1 FROM dbo.AppointmentStatus WHERE Name = N'Подтверждена')
    INSERT INTO dbo.AppointmentStatus (Name) VALUES (N'Подтверждена');
IF NOT EXISTS (SELECT 1 FROM dbo.AppointmentStatus WHERE Name = N'Завершена')
    INSERT INTO dbo.AppointmentStatus (Name) VALUES (N'Завершена');
IF NOT EXISTS (SELECT 1 FROM dbo.AppointmentStatus WHERE Name = N'Отменена')
    INSERT INTO dbo.AppointmentStatus (Name) VALUES (N'Отменена');

/* ---------- Категории услуг ---------- */
IF NOT EXISTS (SELECT 1 FROM dbo.ServiceCategory WHERE Name = N'Ногтевой сервис')
    INSERT INTO dbo.ServiceCategory (Name) VALUES (N'Ногтевой сервис');
IF NOT EXISTS (SELECT 1 FROM dbo.ServiceCategory WHERE Name = N'Волосы и укладки')
    INSERT INTO dbo.ServiceCategory (Name) VALUES (N'Волосы и укладки');
IF NOT EXISTS (SELECT 1 FROM dbo.ServiceCategory WHERE Name = N'Косметология')
    INSERT INTO dbo.ServiceCategory (Name) VALUES (N'Косметология');
IF NOT EXISTS (SELECT 1 FROM dbo.ServiceCategory WHERE Name = N'Брови и ресницы')
    INSERT INTO dbo.ServiceCategory (Name) VALUES (N'Брови и ресницы');

/* ---------- Услуги ---------- */
IF NOT EXISTS (SELECT 1 FROM dbo.Service WHERE Name = N'Маникюр классический')
    INSERT INTO dbo.Service (CategoryId, Name, Price, DurationMinutes, IsActive)
    VALUES ((SELECT CategoryId FROM dbo.ServiceCategory WHERE Name = N'Ногтевой сервис'), N'Маникюр классический', 1600.00, 60, 1);
IF NOT EXISTS (SELECT 1 FROM dbo.Service WHERE Name = N'Маникюр с покрытием')
    INSERT INTO dbo.Service (CategoryId, Name, Price, DurationMinutes, IsActive)
    VALUES ((SELECT CategoryId FROM dbo.ServiceCategory WHERE Name = N'Ногтевой сервис'), N'Маникюр с покрытием', 2400.00, 90, 1);
IF NOT EXISTS (SELECT 1 FROM dbo.Service WHERE Name = N'Педикюр с покрытием')
    INSERT INTO dbo.Service (CategoryId, Name, Price, DurationMinutes, IsActive)
    VALUES ((SELECT CategoryId FROM dbo.ServiceCategory WHERE Name = N'Ногтевой сервис'), N'Педикюр с покрытием', 3000.00, 105, 1);
IF NOT EXISTS (SELECT 1 FROM dbo.Service WHERE Name = N'Стрижка и укладка')
    INSERT INTO dbo.Service (CategoryId, Name, Price, DurationMinutes, IsActive)
    VALUES ((SELECT CategoryId FROM dbo.ServiceCategory WHERE Name = N'Волосы и укладки'), N'Стрижка и укладка', 3200.00, 60, 1);
IF NOT EXISTS (SELECT 1 FROM dbo.Service WHERE Name = N'Окрашивание волос')
    INSERT INTO dbo.Service (CategoryId, Name, Price, DurationMinutes, IsActive)
    VALUES ((SELECT CategoryId FROM dbo.ServiceCategory WHERE Name = N'Волосы и укладки'), N'Окрашивание волос', 5900.00, 150, 1);
IF NOT EXISTS (SELECT 1 FROM dbo.Service WHERE Name = N'Укладка феном')
    INSERT INTO dbo.Service (CategoryId, Name, Price, DurationMinutes, IsActive)
    VALUES ((SELECT CategoryId FROM dbo.ServiceCategory WHERE Name = N'Волосы и укладки'), N'Укладка феном', 1700.00, 40, 1);
IF NOT EXISTS (SELECT 1 FROM dbo.Service WHERE Name = N'Уход за лицом базовый')
    INSERT INTO dbo.Service (CategoryId, Name, Price, DurationMinutes, IsActive)
    VALUES ((SELECT CategoryId FROM dbo.ServiceCategory WHERE Name = N'Косметология'), N'Уход за лицом базовый', 3800.00, 75, 1);
IF NOT EXISTS (SELECT 1 FROM dbo.Service WHERE Name = N'Химический пилинг')
    INSERT INTO dbo.Service (CategoryId, Name, Price, DurationMinutes, IsActive)
    VALUES ((SELECT CategoryId FROM dbo.ServiceCategory WHERE Name = N'Косметология'), N'Химический пилинг', 4500.00, 60, 1);
IF NOT EXISTS (SELECT 1 FROM dbo.Service WHERE Name = N'Коррекция и окрашивание бровей')
    INSERT INTO dbo.Service (CategoryId, Name, Price, DurationMinutes, IsActive)
    VALUES ((SELECT CategoryId FROM dbo.ServiceCategory WHERE Name = N'Брови и ресницы'), N'Коррекция и окрашивание бровей', 1500.00, 45, 1);
IF NOT EXISTS (SELECT 1 FROM dbo.Service WHERE Name = N'Наращивание ресниц')
    INSERT INTO dbo.Service (CategoryId, Name, Price, DurationMinutes, IsActive)
    VALUES ((SELECT CategoryId FROM dbo.ServiceCategory WHERE Name = N'Брови и ресницы'), N'Наращивание ресниц', 3000.00, 120, 1);

/* ---------- Пользователи (пароль Lakmus2026!) ---------- */
IF NOT EXISTS (SELECT 1 FROM dbo.[User] WHERE Phone = N'+79990000000')
    INSERT INTO dbo.[User] (RoleId, FullName, Phone, PasswordHash, IsActive)
    VALUES ((SELECT RoleId FROM dbo.[Role] WHERE Name = N'Администратор'), N'Алла Громова', N'+79990000000',
            N'v1.100000.i5AaoTvZOr3mjZE6rYRbcQ==.hGqVZIRb+twM+eNwU/OtAEUjedcjx206Bk881cNgSiY=', 1);

IF NOT EXISTS (SELECT 1 FROM dbo.[User] WHERE Phone = N'+79990000001')
    INSERT INTO dbo.[User] (RoleId, FullName, Phone, PasswordHash, IsActive)
    VALUES ((SELECT RoleId FROM dbo.[Role] WHERE Name = N'Мастер'), N'Анна Смирнова', N'+79990000001',
            N'v1.100000.qwvDrCBAQe7I2EY/75efwg==.NYtr0nu3WQi69Nl1ENWDRa9Nc4swF9P65LnyDp9JfQ0=', 1);
IF NOT EXISTS (SELECT 1 FROM dbo.[User] WHERE Phone = N'+79990000002')
    INSERT INTO dbo.[User] (RoleId, FullName, Phone, PasswordHash, IsActive)
    VALUES ((SELECT RoleId FROM dbo.[Role] WHERE Name = N'Мастер'), N'Елена Волкова', N'+79990000002',
            N'v1.100000.B+OM0HiCyPD+zQYRlYDf4w==.TT7AdSZxkzxmLeympVi7bzcYJWYcCMcj2/nn8AQiBgA=', 1);
IF NOT EXISTS (SELECT 1 FROM dbo.[User] WHERE Phone = N'+79990000003')
    INSERT INTO dbo.[User] (RoleId, FullName, Phone, PasswordHash, IsActive)
    VALUES ((SELECT RoleId FROM dbo.[Role] WHERE Name = N'Мастер'), N'Мария Соколова', N'+79990000003',
            N'v1.100000.DPFt3+3liENl0ZeFVVfFsg==.lXbnUqsxxrmlnvtjnVZGJrljX0MuX7Qqiw6ptPVFYtc=', 1);

IF NOT EXISTS (SELECT 1 FROM dbo.[User] WHERE Phone = N'+79990000011')
    INSERT INTO dbo.[User] (RoleId, FullName, Phone, PasswordHash, IsActive)
    VALUES ((SELECT RoleId FROM dbo.[Role] WHERE Name = N'Клиент'), N'Ксения Орлова', N'+79990000011',
            N'v1.100000.0chPr1/zRRIHKw81xOiW7w==.ZcZNmwr9RLYXSJYUAIikXwF8nwZqnCFPaINn59cQWyc=', 1);
IF NOT EXISTS (SELECT 1 FROM dbo.[User] WHERE Phone = N'+79990000012')
    INSERT INTO dbo.[User] (RoleId, FullName, Phone, PasswordHash, IsActive)
    VALUES ((SELECT RoleId FROM dbo.[Role] WHERE Name = N'Клиент'), N'Дарья Миронова', N'+79990000012',
            N'v1.100000.FMhH4OuvqR59WVO7kaRUNg==.DPFpsxykMUa0dQ6Gbz2m1YbnzHB6ElvQo4RRNp6iuf4=', 1);
IF NOT EXISTS (SELECT 1 FROM dbo.[User] WHERE Phone = N'+79990000013')
    INSERT INTO dbo.[User] (RoleId, FullName, Phone, PasswordHash, IsActive)
    VALUES ((SELECT RoleId FROM dbo.[Role] WHERE Name = N'Клиент'), N'Светлана Тихонова', N'+79990000013',
            N'v1.100000.0k2MHLZ1Ct9Yr4ocfxPUbw==.q5szH0CJXZOiCCD/lGmnEPipqQh/00i1EffcG8lqrcI=', 1);

/* ---------- Профили мастеров ---------- */
IF NOT EXISTS (SELECT 1 FROM dbo.Master m JOIN dbo.[User] u ON u.UserId = m.UserId WHERE u.Phone = N'+79990000001')
    INSERT INTO dbo.Master (UserId, Specialization)
    SELECT UserId, N'Мастер ногтевого сервиса' FROM dbo.[User] WHERE Phone = N'+79990000001';
IF NOT EXISTS (SELECT 1 FROM dbo.Master m JOIN dbo.[User] u ON u.UserId = m.UserId WHERE u.Phone = N'+79990000002')
    INSERT INTO dbo.Master (UserId, Specialization)
    SELECT UserId, N'Стилист-парикмахер' FROM dbo.[User] WHERE Phone = N'+79990000002';
IF NOT EXISTS (SELECT 1 FROM dbo.Master m JOIN dbo.[User] u ON u.UserId = m.UserId WHERE u.Phone = N'+79990000003')
    INSERT INTO dbo.Master (UserId, Specialization)
    SELECT UserId, N'Косметолог-эстетист' FROM dbo.[User] WHERE Phone = N'+79990000003';

/* ---------- Привязка мастер - услуга ---------- */
DECLARE @MAnna int = (SELECT m.MasterId FROM dbo.Master m JOIN dbo.[User] u ON u.UserId = m.UserId WHERE u.Phone = N'+79990000001');
DECLARE @MElena int = (SELECT m.MasterId FROM dbo.Master m JOIN dbo.[User] u ON u.UserId = m.UserId WHERE u.Phone = N'+79990000002');
DECLARE @MMaria int = (SELECT m.MasterId FROM dbo.Master m JOIN dbo.[User] u ON u.UserId = m.UserId WHERE u.Phone = N'+79990000003');

;WITH Links AS (
    SELECT @MAnna AS MasterId, N'Маникюр классический' AS ServiceName
    UNION ALL SELECT @MAnna, N'Маникюр с покрытием'
    UNION ALL SELECT @MAnna, N'Педикюр с покрытием'
    UNION ALL SELECT @MElena, N'Стрижка и укладка'
    UNION ALL SELECT @MElena, N'Окрашивание волос'
    UNION ALL SELECT @MElena, N'Укладка феном'
    UNION ALL SELECT @MMaria, N'Уход за лицом базовый'
    UNION ALL SELECT @MMaria, N'Химический пилинг'
    UNION ALL SELECT @MMaria, N'Коррекция и окрашивание бровей'
    UNION ALL SELECT @MMaria, N'Наращивание ресниц'
)
INSERT INTO dbo.MasterService (MasterId, ServiceId)
SELECT l.MasterId, s.ServiceId
FROM Links l
JOIN dbo.Service s ON s.Name = l.ServiceName
WHERE NOT EXISTS (SELECT 1 FROM dbo.MasterService ms WHERE ms.MasterId = l.MasterId AND ms.ServiceId = s.ServiceId);

/* ---------- Календарь дней: -7 .. +13 от сегодня ---------- */
CREATE TABLE #Days (WorkDate date NOT NULL PRIMARY KEY);
INSERT INTO #Days (WorkDate)
SELECT DATEADD(day, v.n, @Today)
FROM (VALUES (-7),(-6),(-5),(-4),(-3),(-2),(-1),(0),(1),(2),(3),(4),(5),(6),
             (7),(8),(9),(10),(11),(12),(13)) AS v(n);

/* ---------- Смены ----------
   Выходные: день недели вычисляется от фиксированной даты 2026-01-05 (понедельник);
   0 = Пн ... 6 = Вс.
   Анна: 09:00-18:00, выходной Вс. Елена: 10:00-19:00, выходные Пн и Вс.
   Мария: 09:00-18:00, выходные Ср и Вс. */
INSERT INTO dbo.WorkShift (MasterId, WorkDate, StartTime, EndTime)
SELECT @MAnna, d.WorkDate, '09:00', '18:00'
FROM #Days d
WHERE ((DATEDIFF(day, '20260105', d.WorkDate) % 7) + 7) % 7 <> 6
  AND NOT EXISTS (SELECT 1 FROM dbo.WorkShift w WHERE w.MasterId = @MAnna AND w.WorkDate = d.WorkDate);

INSERT INTO dbo.WorkShift (MasterId, WorkDate, StartTime, EndTime)
SELECT @MElena, d.WorkDate, '10:00', '19:00'
FROM #Days d
WHERE ((DATEDIFF(day, '20260105', d.WorkDate) % 7) + 7) % 7 NOT IN (0, 6)
  AND NOT EXISTS (SELECT 1 FROM dbo.WorkShift w WHERE w.MasterId = @MElena AND w.WorkDate = d.WorkDate);

INSERT INTO dbo.WorkShift (MasterId, WorkDate, StartTime, EndTime)
SELECT @MMaria, d.WorkDate, '09:00', '18:00'
FROM #Days d
WHERE ((DATEDIFF(day, '20260105', d.WorkDate) % 7) + 7) % 7 NOT IN (2, 6)
  AND NOT EXISTS (SELECT 1 FROM dbo.WorkShift w WHERE w.MasterId = @MMaria AND w.WorkDate = d.WorkDate);

/* ---------- Записи ----------
   DayOffset = смещение дня от сегодня, StartMin = минуты от 00:00. */
CREATE TABLE #Apps (
    ClientPhone  nvarchar(12)  NOT NULL,
    MasterPhone  nvarchar(12)  NOT NULL,
    ServiceName  nvarchar(100) NOT NULL,
    StatusName   nvarchar(50)  NOT NULL,
    DayOffset          int           NOT NULL,
    StartMin     int           NOT NULL
);

INSERT INTO #Apps (ClientPhone, MasterPhone, ServiceName, StatusName, DayOffset, StartMin) VALUES
    (N'+79990000011', N'+79990000001', N'Маникюр классический',           N'Завершена',     -5,  600),
    (N'+79990000012', N'+79990000002', N'Стрижка и укладка',              N'Завершена',     -2,  660),
    (N'+79990000013', N'+79990000003', N'Химический пилинг',              N'Завершена',     -3,  900),
    (N'+79990000011', N'+79990000003', N'Коррекция и окрашивание бровей', N'Завершена',     -1,  720),
    (N'+79990000011', N'+79990000001', N'Маникюр с покрытием',            N'Подтверждена',   1,  660),
    (N'+79990000012', N'+79990000002', N'Стрижка и укладка',              N'Подтверждена',   2,  720),
    (N'+79990000013', N'+79990000003', N'Уход за лицом базовый',          N'Подтверждена',   4,  840),
    (N'+79990000011', N'+79990000002', N'Окрашивание волос',              N'Подтверждена',   5,  600),
    (N'+79990000012', N'+79990000001', N'Педикюр с покрытием',            N'Подтверждена',   8,  780),
    (N'+79990000013', N'+79990000003', N'Наращивание ресниц',             N'Подтверждена',   9,  600);

INSERT INTO dbo.Appointment (ClientId, MasterId, ServiceId, StatusId, StartTime, WorkShiftId)
SELECT c.UserId,
       m.MasterId,
       s.ServiceId,
       st.StatusId,
       DATEADD(minute, a.StartMin, CAST(DATEADD(day, a.DayOffset, @Today) AS datetime2(0))),
       ws.WorkShiftId
FROM #Apps a
JOIN dbo.[User] c            ON c.Phone = a.ClientPhone
JOIN dbo.[User] mu           ON mu.Phone = a.MasterPhone
JOIN dbo.Master m            ON m.UserId = mu.UserId
JOIN dbo.Service s           ON s.Name = a.ServiceName
JOIN dbo.AppointmentStatus st ON st.Name = a.StatusName
JOIN dbo.WorkShift ws        ON ws.MasterId = m.MasterId AND ws.WorkDate = DATEADD(day, a.DayOffset, @Today)
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.Appointment x
    WHERE x.MasterId = m.MasterId
      AND x.StartTime = DATEADD(minute, a.StartMin, CAST(DATEADD(day, a.DayOffset, @Today) AS datetime2(0))));

DROP TABLE #Apps;
DROP TABLE #Days;

COMMIT TRANSACTION;
PRINT N'Seed Lakmus: готово.';
