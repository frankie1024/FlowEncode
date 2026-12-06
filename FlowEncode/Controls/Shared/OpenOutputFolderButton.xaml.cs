using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using FlowEncode.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FlowEncode.Controls.Shared;

public sealed partial class OpenOutputFolderButton : UserControl
{
    public static readonly DependencyProperty FolderPathProperty = DependencyProperty.Register(
        nameof(FolderPath), typeof(string), typeof(OpenOutputFolderButton),
        new PropertyMetadata(null, OnFolderPathChanged));

    public static readonly DependencyProperty TextsProperty = DependencyProperty.Register(
        nameof(Texts), typeof(AppText), typeof(OpenOutputFolderButton), new PropertyMetadata(null));

    public OpenOutputFolderButton()
    {
        InitializeComponent();
    }

    public string? FolderPath { get => (string?)GetValue(FolderPathProperty); set => SetValue(FolderPathProperty, value); }

    public AppText? Texts { get => (AppText?)GetValue(TextsProperty); set => SetValue(TextsProperty, value); }

    private static void OnFolderPathChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var control = (OpenOutputFolderButton)sender;
        control.Visibility = string.IsNullOrWhiteSpace(control.FolderPath) ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void OpenButton_Click(object sender, RoutedEventArgs e)
    {
        if (FolderPath is not { Length: > 0 } path || Texts is not { } texts)
        {
            return;
        }

        await UiActionGuard.RunAsync(this, nameof(OpenOutputFolderButton), nameof(OpenButton_Click),
            texts.OpenOutputFolderErrorTitle, texts.CloseButton, () =>
            {
                if (!Directory.Exists(path))
                {
                    throw new DirectoryNotFoundException(texts.OutputFolderUnavailable(path));
                }

                var explorerPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                // Explorer treats unquoted commas as separators. End the quoted directory in "." to handle roots too.
                var startInfo = new ProcessStartInfo(explorerPath)
                {
                    UseShellExecute = true,
                    Arguments = $"\"{Path.Combine(path, ".")}\""
                };
                using var process = Process.Start(startInfo);
                return Task.CompletedTask;
            });
    }
}
