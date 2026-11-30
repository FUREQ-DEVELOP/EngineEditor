using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Aeris.Engine;
using Aeris.Packages;
using Microsoft.Win32;

namespace Aeris.Editor;

public partial class MainWindow : Window
{
    private readonly AtmeraViewport viewport = new();
    private string projectRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        "Aeris Projects", "Untitled");
    private Scene scene = new();
    private string ScenePath => Path.Combine(projectRoot, "Scenes", "Main.scene.json");

    public MainWindow()
    {
        InitializeComponent();
        viewport.Failed += message => Status.Text = message;
        ViewportContent.Content = viewport;
        OpenProject(projectRoot);
        Loaded += (_, _) => DeviceLabel.Text = viewport.DeviceInfo;
    }

    private void OpenProject(string path)
    {
        var newRoot = Path.GetFullPath(path);
        Directory.CreateDirectory(newRoot);
        var newScenePath = Path.Combine(newRoot, "Scenes", "Main.scene.json");
        Scene newScene;
        try { newScene = File.Exists(newScenePath) ? Scene.Load(newScenePath) : new Scene(); }
        catch (Exception error)
        {
            MessageBox.Show(this, error.Message, "Scene could not be opened", MessageBoxButton.OK,
                MessageBoxImage.Error);
            return;
        }
        projectRoot = newRoot;
        scene = newScene;
        ProjectLabel.Text = projectRoot;
        ScenePathLabel.Text = ScenePath;
        RefreshScene();
        PackageStatus.Text = "Packages are installed only in this project.";
        Status.Text = "Project opened";
    }

    private void RefreshScene(SceneObject? selected = null)
    {
        Hierarchy.ItemsSource = null;
        Hierarchy.ItemsSource = scene.Objects;
        Hierarchy.SelectedItem = selected;
        viewport.SetScene(scene);
        DeviceLabel.Text = viewport.DeviceInfo;
    }

    private void OpenProject_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Open Aeris project", InitialDirectory = projectRoot };
        if (dialog.ShowDialog(this) == true) OpenProject(dialog.FolderName);
    }

    private void SaveScene_Click(object sender, RoutedEventArgs e)
    {
        try { scene.Save(ScenePath); Status.Text = "Scene saved to " + ScenePath; }
        catch (Exception error) { Status.Text = error.Message; }
    }

    private void AddCube_Click(object sender, RoutedEventArgs e)
    {
        var cube = scene.AddCube();
        RefreshScene(cube);
        Status.Text = "Cube added. Save Scene to keep it.";
    }

    private void BackendSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DeviceLabel is null || BackendSelector.SelectedItem is not ComboBoxItem item) return;
        viewport.SetBackend((string)item.Content);
        DeviceLabel.Text = viewport.DeviceInfo;
    }

    private void Hierarchy_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Inspector is null) return;
        var selected = Hierarchy.SelectedItem as SceneObject;
        Inspector.IsEnabled = selected is not null;
        if (selected is null) return;
        ObjectName.Text = selected.Name;
        PositionX.Text = selected.X.ToString(CultureInfo.InvariantCulture);
        PositionY.Text = selected.Y.ToString(CultureInfo.InvariantCulture);
        PositionZ.Text = selected.Z.ToString(CultureInfo.InvariantCulture);
    }

    private void ApplyTransform_Click(object sender, RoutedEventArgs e)
    {
        if (Hierarchy.SelectedItem is not SceneObject selected) return;
        if (!double.TryParse(PositionX.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ||
            !double.TryParse(PositionY.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) ||
            !double.TryParse(PositionZ.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var z) ||
            !double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z))
        {
            Status.Text = "Position must contain finite numbers (use . for decimals).";
            return;
        }
        selected.Name = string.IsNullOrWhiteSpace(ObjectName.Text) ? "Cube" : ObjectName.Text.Trim();
        selected.X = x; selected.Y = y; selected.Z = z;
        RefreshScene(selected);
        Status.Text = "Transform updated. Save Scene to keep it.";
    }

    private async Task Install(PackageSpec package)
    {
        PackageStatus.Text = $"Downloading {package.Component} {package.Version}…";
        try
        {
            var path = await PackageInstaller.InstallAsync(projectRoot, package);
            PackageStatus.Text = "Installed: " + path;
        }
        catch (Exception error) { PackageStatus.Text = error.Message; }
    }

    private async void InstallBloom_Click(object sender, RoutedEventArgs e) =>
        await Install(PackageSpec.Bloom("0.1.0"));
    private async void InstallModuleFramework_Click(object sender, RoutedEventArgs e) =>
        await Install(PackageSpec.ModuleFramework("0.1.0"));
    private async void InstallEnginePlugin_Click(object sender, RoutedEventArgs e)
    {
        try { await Install(PackageSpec.EnginePlugin(PluginId.Text.Trim(), PluginVersion.Text.Trim())); }
        catch (Exception error) { PackageStatus.Text = error.Message; }
    }
}
