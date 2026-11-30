using System;
using System.Globalization;

namespace Prep.Dynamics.Plugins
{
    /// <summary>
    /// Разбор Unsecure configuration шага. Пример строки: "threshold=10000".
    /// Пустая или кривая строка — берём значение по умолчанию, а не падаем:
    /// ошибка в конфиге не должна блокировать сохранение у всех пользователей.
    /// </summary>
    public static class PluginSettings
    {
        public const decimal DefaultThreshold = 10000m;

        public static decimal ParseThreshold(string unsecureConfig)
        {
            if (string.IsNullOrWhiteSpace(unsecureConfig))
            {
                return DefaultThreshold;
            }

            foreach (var part in unsecureConfig.Split(';'))
            {
                var pair = part.Split('=');
                if (pair.Length == 2
                    && string.Equals(pair[0].Trim(), "threshold", StringComparison.OrdinalIgnoreCase)
                    && decimal.TryParse(pair[1].Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
                    && value > 0m)
                {
                    return value;
                }
            }

            return DefaultThreshold;
        }
    }
}
