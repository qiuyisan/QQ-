using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Markup;

namespace QQLightNotify
{
    public static class XamlHelper
    {
        public static Window LoadWindow(string resourceName)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
            {
                if (stream == null) throw new InvalidOperationException("Missing embedded XAML: " + resourceName);
                var window = XamlReader.Load(stream) as Window;
                if (window == null) throw new InvalidOperationException("Embedded XAML is not a window: " + resourceName);
                return window;
            }
        }

        public static T Find<T>(FrameworkElement root, string name) where T : class
        {
            T value = root.FindName(name) as T;
            if (value == null) throw new InvalidOperationException("Missing XAML element: " + name);
            return value;
        }
    }
}
