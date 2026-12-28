using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Markup;

namespace SmartBreak.App;

internal static class AppText
{
    private sealed record Translation(CultureInfo Culture, Dictionary<string, string> Strings);

    private static readonly Translation Russian = Load("ru");
    private static readonly Translation English = Load("en");
    private static volatile Translation active = Russian;
    private static ResourceDictionary? activeDictionary;

    internal static string NormalizeLanguage(string? language) => language == "en" ? "en" : "ru";

    internal static void Apply(ResourceDictionary applicationResources, string language)
    {
        var selected = NormalizeLanguage(language) == "en" ? English : Russian;
        var dictionary = new ResourceDictionary { ["UiLanguage"] = XmlLanguage.GetLanguage(selected.Culture.Name) };
        foreach (var (key, value) in selected.Strings)
        {
            dictionary.Add(key, value);
        }

        var dictionaries = applicationResources.MergedDictionaries;
        int previous = activeDictionary is null ? -1 : dictionaries.IndexOf(activeDictionary);
        active = selected;
        if (previous >= 0)
        {
            dictionaries[previous] = dictionary;
        }
        else
        {
            dictionaries.Add(dictionary);
        }
        activeDictionary = dictionary;
    }

    internal static string Text(string key) => active.Strings[key];

    internal static string FormatText(string key, params object?[] values)
    {
        var selected = active;
        return string.Format(selected.Culture, selected.Strings[key], values);
    }

    private static Translation Load(string language)
    {
        using var stream = typeof(AppText).Assembly.GetManifestResourceStream($"SmartBreak.App.Resources.Strings-{language}.json")
            ?? throw new InvalidOperationException($"Missing SmartBreak translations for '{language}'.");
        var strings = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)
            ?? throw new InvalidOperationException($"Empty SmartBreak translations for '{language}'.");
        return new Translation(CultureInfo.GetCultureInfo(language), strings);
    }
}
