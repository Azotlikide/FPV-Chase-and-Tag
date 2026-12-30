using System.Windows;

namespace FPVChaseAndTag.App.Services;

public static class LocalizationService
{
    private static readonly Uri EnglishResources = new(
        "pack://application:,,,/FPVChaseAndTag;component/Resources/Strings.en.xaml",
        UriKind.Absolute);

    public static string CurrentLanguage => "en";

    public static void Initialize()
    {
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        if (dictionaries.Any(dictionary => dictionary.Source == EnglishResources))
        {
            return;
        }

        dictionaries.Add(new ResourceDictionary
        {
            Source = EnglishResources,
        });
    }

    public static string Get(string key) =>
        Application.Current.TryFindResource(key) as string ?? key;
}
