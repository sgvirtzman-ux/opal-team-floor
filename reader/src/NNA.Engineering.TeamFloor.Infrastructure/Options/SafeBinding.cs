using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace NNA.Engineering.TeamFloor.Infrastructure.Options;

internal static class SafeBinding
{
    /// <summary>
    /// Binds a section, first checking that every number setting is a number. The configuration
    /// binder's own error quotes the bad value; this one names only the setting.
    /// </summary>
    public static OptionsBuilder<T> BindSafely<T>(this OptionsBuilder<T> builder, IConfigurationSection section)
        where T : class
        => builder.Configure(options =>
        {
            var failures = new List<string>();
            foreach (var property in typeof(T).GetProperties().Where(p => p.CanWrite))
            {
                var raw = section[property.Name];
                if (string.IsNullOrWhiteSpace(raw))
                {
                    continue;
                }

                var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
                if (type == typeof(int) && !int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                {
                    failures.Add($"{section.Path}:{property.Name} must be a whole number");
                }
                else if (type == typeof(double) && !double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                {
                    failures.Add($"{section.Path}:{property.Name} must be a number");
                }
            }

            if (failures.Count > 0)
            {
                throw new OptionsValidationException(Microsoft.Extensions.Options.Options.DefaultName, typeof(T), failures);
            }

            section.Bind(options);
        });
}
