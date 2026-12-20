namespace FloatDesk.Core.Models;

public sealed record ProductOperationRequest(string Action, Guid EnvironmentId, string? Option = null);
