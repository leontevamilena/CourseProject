namespace Lakmus.App.Services;

// ============ Роли и статусы (имена как в БД, см. docs/SPEC.md) ============
public static class RoleNames
{
    public const string Client = "Клиент";
    public const string Master = "Мастер";
    public const string Admin = "Администратор";
}

public static class StatusNames
{
    public const string Confirmed = "Подтверждена";
    public const string Completed = "Завершена";
    public const string Cancelled = "Отменена";
}

// ============ DTO (UI работает только с ними, не с сущностями EF) ============
public record UserDto(int UserId, string FullName, string Phone, string Role, bool IsActive, DateTime CreatedAt, int? MasterId);

public record CategoryDto(int CategoryId, string Name);

public record ServiceDto(int ServiceId, int CategoryId, string CategoryName, string Name,
                         decimal Price, int DurationMinutes, bool IsActive);

public record MasterDto(int MasterId, int UserId, string FullName, string Specialization, IReadOnlyList<int> ServiceIds,
                        string Phone = "", bool IsActive = true);

public record ShiftDto(int WorkShiftId, int MasterId, string MasterName, DateOnly WorkDate, TimeOnly StartTime, TimeOnly EndTime);

public record AppointmentDto(int AppointmentId, int ClientId, string ClientName, string ClientPhone,
                             int MasterId, string MasterName, int ServiceId, string ServiceName,
                             decimal Price, int DurationMinutes, string Status,
                             DateTime StartTime, DateTime EndTime);

public record ClientSummaryDto(int UserId, string FullName, string Phone, bool IsActive, int VisitsCount, DateTime? LastVisit);

/// <summary>Результат операции без исключений: Error — текст для показа пользователю.</summary>
public record Result(bool Ok, string? Error = null)
{
    public static Result Success() => new(true);
    public static Result Fail(string error) => new(false, error);
}

public record Result<T>(bool Ok, T? Value, string? Error = null)
{
    public static Result<T> Success(T value) => new(true, value);
    public static Result<T> Fail(string error) => new(false, default, error);
}

// ============ Сессия (singleton) ============
public interface ISession
{
    UserDto? CurrentUser { get; }
    bool IsAuthenticated { get; }
    bool IsInRole(string role);
    void SignIn(UserDto user);
    void SignOut();
    event Action? Changed;
}

// ============ Сервисы (scoped на операцию: каждый метод создаёт свой DbContext) ============
public interface IAuthService
{
    /// Вход по телефону (+7XXXXXXXXXX) и паролю. Неактивный пользователь войти не может.
    Task<Result<UserDto>> LoginAsync(string phone, string password);
    /// Регистрация клиента. Проверки: ФИО не пусто, телефон по маске +7 и 10 цифр, пароль >= 6 символов, телефон уникален.
    Task<Result<UserDto>> RegisterAsync(string fullName, string phone, string password);
}

public interface ICatalogService
{
    Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync();
    Task<IReadOnlyList<ServiceDto>> GetServicesAsync(bool activeOnly = true);
    Task<IReadOnlyList<MasterDto>> GetMastersAsync();
    Task<Result> SaveServiceAsync(ServiceDto service);      // ServiceId == 0 → создать; цена >= 0, длительность > 0
    Task<Result> SetServiceActiveAsync(int serviceId, bool isActive);
    Task<Result> SaveCategoryAsync(CategoryDto category);   // CategoryId == 0 → создать; имя уникально
    /// Удалить услугу. Нельзя, если на неё есть записи (любого статуса): Fail с текстом, предлагающим скрыть услугу.
    /// Привязки MasterService удаляются вместе с услугой.
    Task<Result> DeleteServiceAsync(int serviceId);
    /// Удалить категорию. Нельзя, если в ней есть услуги (в т.ч. скрытые): Fail с понятным текстом.
    Task<Result> DeleteCategoryAsync(int categoryId);
}

public interface IScheduleService
{
    /// Свободные времена начала для услуги у мастера в дату. Сетка 30 минут от начала смены;
    /// слот свободен, если [start, start+длительность) целиком внутри смены, не в прошлом
    /// и не пересекается с неотменёнными записями мастера. excludeAppointmentId — для переноса.
    Task<IReadOnlyList<DateTime>> GetFreeSlotsAsync(int masterId, int serviceId, DateOnly date, int? excludeAppointmentId = null);
    /// Мастера, которые оказывают услугу.
    Task<IReadOnlyList<MasterDto>> GetMastersForServiceAsync(int serviceId);
    Task<IReadOnlyList<ShiftDto>> GetShiftsAsync(DateOnly from, DateOnly to, int? masterId = null);
    /// Создать/изменить смену (WorkShiftId == 0 → создать). Одна смена на мастера в день; Start < End;
    /// нельзя сузить смену так, чтобы существующие записи вышли за её границы.
    Task<Result> SaveShiftAsync(ShiftDto shift);
    /// Удалить смену. Нельзя, если есть неотменённые записи (подтверждённые или завершённые).
    /// Если на смене только ОТМЕНЁННЫЕ записи — они удаляются вместе со сменой (одной транзакцией).
    Task<Result> DeleteShiftAsync(int workShiftId);
}

public interface IBookingService
{
    /// Создать запись. Права: клиент создаёт для себя, админ — для любого клиента.
    /// Проверки: слот реально свободен (повторно, внутри транзакции), мастер оказывает услугу, услуга активна.
    Task<Result<AppointmentDto>> CreateAsync(int clientId, int masterId, int serviceId, DateTime start);
    Task<Result<AppointmentDto>> RescheduleAsync(int appointmentId, int actingUserId, DateTime newStart);
    Task<Result> CancelAsync(int appointmentId, int actingUserId);   // владелец записи или админ; только будущие, не завершённые
    Task<Result> CompleteAsync(int appointmentId, int actingUserId); // мастер-владелец или админ; не раньше начала
    Task<IReadOnlyList<AppointmentDto>> GetForClientAsync(int clientId);
    Task<IReadOnlyList<AppointmentDto>> GetForMasterAsync(int masterId, DateOnly? date = null);
    Task<IReadOnlyList<AppointmentDto>> GetAllAsync(DateOnly from, DateOnly to);
}

public interface IUserAdminService
{
    Task<IReadOnlyList<ClientSummaryDto>> GetClientsAsync(string? search = null);
    Task<IReadOnlyList<AppointmentDto>> GetClientHistoryAsync(int clientId);
    Task<Result> SetUserActiveAsync(int userId, bool isActive);
    Task<Result> ResetPasswordAsync(int userId, string newPassword);
    Task<Result> SaveMasterAsync(string fullName, string phone, string password, string specialization, IReadOnlyList<int> serviceIds, int? masterId = null);
    Task<Result> SetMasterServicesAsync(int masterId, IReadOnlyList<int> serviceIds);
    /// Изменить данные сотрудника-мастера: ФИО (не пусто), телефон (маска +7, уникален, нормализация как при регистрации),
    /// специализация (не пусто). Пароль не меняется (для него есть ResetPasswordAsync по UserId).
    Task<Result> UpdateMasterAsync(int masterId, string fullName, string phone, string specialization);
    /// Удалить сотрудника-мастера. Нельзя, если на него есть записи (любого статуса): Fail с советом отключить сотрудника
    /// (SetUserActiveAsync). Иначе одной транзакцией удаляются его смены (они без записей), привязки услуг, Master и User.
    Task<Result> DeleteMasterAsync(int masterId);
}

