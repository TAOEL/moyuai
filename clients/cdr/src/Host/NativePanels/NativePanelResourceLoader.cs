using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Moyu.Cdr.Host.NativePanels
{
    internal static class NativePanelResourceLoader
    {
        private static readonly Uri[] StyleResourceUris =
        {
            new Uri("/Moyu.Cdr.Host;component/NativePanels/Styles/NativeButtonStyles.xaml", UriKind.Relative),
            new Uri("/Moyu.Cdr.Host;component/NativePanels/Styles/NativeFormStyles.xaml", UriKind.Relative),
            new Uri("/Moyu.Cdr.Host;component/NativePanels/Styles/NativeWindowStyles.xaml", UriKind.Relative)
        };

        public static NativePanelThemeMode CurrentTheme { get; private set; } = NativePanelThemeMode.Light;

        public static void SetTheme(NativePanelThemeMode theme)
        {
            CurrentTheme = theme;
        }

        public static void MergeInto(FrameworkElement element)
        {
            MergeInto(element, CurrentTheme);
        }

        public static void MergeInto(FrameworkElement element, NativePanelThemeMode theme)
        {
            element.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = GetThemeUri(theme) });

            foreach (var uri in StyleResourceUris)
            {
                element.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = uri });
            }
        }

        public static void RefreshThemeTree(DependencyObject root, NativePanelThemeMode theme)
        {
            RefreshThemeTree(root, theme, new HashSet<DependencyObject>(DependencyObjectReferenceComparer.Instance));
        }

        private static void RefreshThemeTree(DependencyObject root, NativePanelThemeMode theme, ISet<DependencyObject> visited)
        {
            if (!visited.Add(root))
            {
                return;
            }

            if (root is FrameworkElement element && HasThemeDictionary(element))
            {
                RefreshTheme(element, theme);
            }

            if (root is Visual || root is Visual3D)
            {
                var visualChildCount = VisualTreeHelper.GetChildrenCount(root);
                for (var index = 0; index < visualChildCount; index++)
                {
                    RefreshThemeTree(VisualTreeHelper.GetChild(root, index), theme, visited);
                }
            }

            foreach (var logicalChild in LogicalTreeHelper.GetChildren(root))
            {
                if (logicalChild is DependencyObject dependencyObject)
                {
                    RefreshThemeTree(dependencyObject, theme, visited);
                }
            }
        }

        private static bool HasThemeDictionary(FrameworkElement element)
        {
            var dictionaries = element.Resources.MergedDictionaries;
            for (var index = 0; index < dictionaries.Count; index++)
            {
                if (IsThemeDictionary(dictionaries[index]))
                {
                    return true;
                }
            }

            return false;
        }

        private static void RefreshTheme(FrameworkElement element, NativePanelThemeMode theme)
        {
            var dictionaries = element.Resources.MergedDictionaries;
            for (var index = dictionaries.Count - 1; index >= 0; index--)
            {
                if (IsThemeDictionary(dictionaries[index]))
                {
                    dictionaries.RemoveAt(index);
                }
            }

            dictionaries.Insert(0, new ResourceDictionary { Source = GetThemeUri(theme) });
        }

        private static bool IsThemeDictionary(ResourceDictionary dictionary)
        {
            var source = dictionary.Source?.OriginalString ?? string.Empty;
            return source.IndexOf("/NativePanels/Themes/Native", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static Uri GetThemeUri(NativePanelThemeMode theme)
        {
            var fileName = theme == NativePanelThemeMode.Dark ? "NativeDarkTheme.xaml" : "NativeLightTheme.xaml";
            return new Uri("/Moyu.Cdr.Host;component/NativePanels/Themes/" + fileName, UriKind.Relative);
        }

        private sealed class DependencyObjectReferenceComparer : IEqualityComparer<DependencyObject>
        {
            internal static readonly DependencyObjectReferenceComparer Instance = new DependencyObjectReferenceComparer();

            private DependencyObjectReferenceComparer()
            {
            }

            public bool Equals(DependencyObject? x, DependencyObject? y)
            {
                return ReferenceEquals(x, y);
            }

            public int GetHashCode(DependencyObject obj)
            {
                return RuntimeHelpers.GetHashCode(obj);
            }
        }
    }
}
