using SmartHouse.Modules.Security.Authorization.Rights.Models;
using System.Reflection;

namespace SmartHouse.Modules.Security.Authorization.Rights.Services;

public sealed class PermissionChecker
{
    private readonly IReadOnlyList<OnlineUserActionRight> _rights;

    private static readonly Dictionary<UserAccessRight, PropertyInfo?> PermissionProperties =
        Enum.GetValues<UserAccessRight>()
            .ToDictionary(
                action => action,
                action =>
                {
                    var propertyName = $"{action}s";

                    return typeof(OnlineUserActionRight).GetProperty(
                        propertyName,
                        BindingFlags.Public |
                        BindingFlags.Instance |
                        BindingFlags.IgnoreCase);
                });

    public PermissionChecker(IReadOnlyList<OnlineUserActionRight> rights)
    {
        _rights = rights ?? Array.Empty<OnlineUserActionRight>();
    }

    public bool HasPermission(string rightCode, UserAccessRight action)
    {
        if (string.IsNullOrWhiteSpace(rightCode))
            return false;

        if (!PermissionProperties.TryGetValue(action, out var property) || property is null)
            return false;

        var right = _rights.FirstOrDefault(x =>
            string.Equals(x.RightCode, rightCode, StringComparison.OrdinalIgnoreCase));

        if (right is null)
            return false;

        var rawValue = property.GetValue(right);

        return rawValue switch
        {
            int intValue => intValue == 1,
            bool boolValue => boolValue,
            string textValue => textValue == "1" ||
                                textValue.Equals("true", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }
}