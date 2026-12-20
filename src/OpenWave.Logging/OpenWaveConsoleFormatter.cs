/*
 * This file is part of OpenWave P2P Radio <https://github.com/StevenJDH/OpenWave-P2P-Radio>.
 * Copyright (C) 2026-2027 Steven Jenkins De Haro.
 *
 * OpenWave P2P Radio is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * OpenWave P2P Radio is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with OpenWave P2P Radio.  If not, see <http://www.gnu.org/licenses/>.
 */

using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;

namespace OpenWave.Logging;

/// <summary>
/// UTC logs with colored severity, category and event labels and indented continuation lines.
/// </summary>
public sealed class OpenWaveConsoleFormatter : ConsoleFormatter
{
    internal const string FormatterName = "openwave";
    private readonly ConsoleLoggingProfile _profile;

    private readonly bool _useColors;
    private const string ResetForeground = "\u001B[39m";
    private const string FallbackOperationColor = "\u001B[95m";
    private const string TrueColorOperationColor = "\u001B[38;2;240;140;250m";
    private readonly string _operationColor;

    public OpenWaveConsoleFormatter(ConsoleLoggingProfile profile) : this(profile, ShouldUseColors(Console.IsOutputRedirected,
        Console.IsErrorRedirected, Environment.GetEnvironmentVariable("NO_COLOR"),
        Environment.GetEnvironmentVariable("TERM")))
    {
        if (_useColors && ConsoleColorSupport.TryEnableTrueColor())
        {
            _operationColor = TrueColorOperationColor;
        }
    }

    internal OpenWaveConsoleFormatter(ConsoleLoggingProfile profile, bool useColors, bool useTrueColor = false)
        : base(FormatterName)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _profile = profile;
        _useColors = useColors;
        _operationColor = useTrueColor ? TrueColorOperationColor : FallbackOperationColor;
    }

    // The provider may route high-severity events to stderr. Keep both streams plain
    // when either is redirected. Honor the conventional NO_COLOR and TERM settings.
    internal static bool ShouldUseColors(bool outputRedirected, bool errorRedirected,
        string? noColor, string? terminal)
        => !outputRedirected && !errorRedirected && string.IsNullOrEmpty(noColor) &&
            !string.Equals(terminal, "dumb", StringComparison.OrdinalIgnoreCase);

    public override void Write<TState>(in LogEntry<TState> logEntry, IExternalScopeProvider? scopeProvider,
        TextWriter textWriter)
    {
        string message = logEntry.Formatter(logEntry.State, logEntry.Exception);

        if (string.IsNullOrEmpty(message) && logEntry.Exception is null)
        {
            return;
        }

        var ownCategory = logEntry.Category.StartsWith(_profile.CategoryPrefix, StringComparison.Ordinal);
        string category = ownCategory ? logEntry.Category[_profile.CategoryPrefix.Length..] : logEntry.Category;
        var builder = new StringBuilder();

        builder.Append(DateTimeOffset.UtcNow.ToString("yyyy-MM-dd HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture))
            .Append(' ');
        AppendLevel(builder, logEntry.LogLevel);
        builder.Append(' ');
        AppendColored(
            builder,
            $"[{LogText.Escape(category)}]",
            ownCategory && _useColors ? CategoryColor(category, logEntry.LogLevel) : string.Empty);
        builder.Append(' ');

        // Only our own messages contain intentional line breaks, and fields are escaped before logging.
        if (ownCategory)
        {
            AppendLines(builder, message ?? string.Empty,
            _useColors ? FindEventHeading(logEntry.State, message ?? string.Empty) : string.Empty);
        }
        else
        {
            builder.Append(LogText.Escape(message ?? string.Empty));
        }

        if (logEntry.Exception is { } exception)
        {
            builder.AppendLine().Append("    ");
            AppendLines(builder, exception.ToString());
        }

        // Write the complete event together so concurrent requests cannot interleave its lines.
        textWriter.Write(builder.AppendLine().ToString());
    }

    private void AppendLines(StringBuilder builder, string message, string heading = "")
    {
        var lines = message.Split('\n');

        if (heading.Length > 0)
        {
            AppendColored(builder, LogText.Escape(heading), _operationColor);
        }

        builder.Append(LogText.Escape(lines[0].TrimEnd('\r')[heading.Length..]));

        for (var index = 1; index < lines.Length; index++)
        {
            builder.AppendLine().Append("    ").Append(LogText.Escape(lines[index].TrimEnd('\r')));
        }
    }

    private void AppendLevel(StringBuilder builder, LogLevel level)
        => AppendColored(builder, LevelText(level), _useColors ? LevelColor(level) : string.Empty);

    private static void AppendColored(StringBuilder builder, string value, string color)
    {
        builder.Append(color).Append(value);

        if (color.Length > 0)
        {
            builder.Append(ResetForeground);
        }
    }

    // Read the explicit structured heading, not a catalog of application message prefixes.
    private static string FindEventHeading<TState>(TState state, string message)
    {
        if (state is not IReadOnlyList<KeyValuePair<string, object?>> fields)
        {
            return string.Empty;
        }

        foreach (var field in fields)
        {
            if (field.Key == "EventHeading" && field.Value is string heading && IsValidHeading(message, heading))
            {
                return heading;
            }
        }

        return string.Empty;
    }

    private static bool IsValidHeading(string message, string heading)
        => heading.Length > 0 && heading.AsSpan().IndexOfAny('\r', '\n') < 0 &&
            message.StartsWith(heading, StringComparison.Ordinal) && IsLabelBoundary(message, heading.Length);

    private static bool IsLabelBoundary(string message, int length)
        => message.Length == length || char.IsWhiteSpace(message[length]) ||
            message[length] is ':' or ';' or '.';

    private static string LevelText(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRACE", LogLevel.Debug => "DEBUG", LogLevel.Information => "INFO",
        LogLevel.Warning => "WARN", LogLevel.Error => "ERROR", LogLevel.Critical => "CRITICAL", _ => "---"
    };

    // Use standard ANSI foreground sequences supported by the built-in console provider.
    // Only formatter-owned labels are colored. Escaped application data never adds ANSI codes.
    private string CategoryColor(string category, LogLevel level)
    {
        if (!_profile.TryGetCategoryColor(category, out var color))
        {
            return string.Empty;
        }

        return CategoryAnsi(ContrastColor(color, level));
    }

    // Preserve severity hues and use blue instead when adjacent labels would share one.
    private static LogColor ContrastColor(LogColor color, LogLevel level) => level switch
    {
        LogLevel.Debug when color is LogColor.Cyan or LogColor.BrightCyan => LogColor.BrightBlue,
        LogLevel.Warning when color is LogColor.Yellow or LogColor.BrightYellow => LogColor.BrightBlue,
        LogLevel.Error or LogLevel.Critical when color is LogColor.Red or LogColor.BrightRed => LogColor.BrightBlue,
        _ => color
    };

    private static string CategoryAnsi(LogColor color) => color switch
    {
        LogColor.Red => "\u001B[31m",
        LogColor.Yellow => "\u001B[33m",
        LogColor.Blue => "\u001B[34m",
        LogColor.Cyan => "\u001B[36m",
        LogColor.BrightRed => "\u001B[91m",
        LogColor.BrightYellow => "\u001B[93m",
        LogColor.BrightBlue => "\u001B[94m",
        LogColor.BrightCyan => "\u001B[96m",
        _ => string.Empty
    };

    private static string LevelColor(LogLevel level) => level switch
    {
        LogLevel.Trace => "\u001B[90m",       // Gray
        LogLevel.Debug => "\u001B[36m",       // Cyan
        LogLevel.Information => "\u001B[32m", // Green
        LogLevel.Warning => "\u001B[33m",     // Yellow
        LogLevel.Error => "\u001B[31m",       // Red
        LogLevel.Critical => "\u001B[91m",    // Bright red
        _ => string.Empty
    };
}
