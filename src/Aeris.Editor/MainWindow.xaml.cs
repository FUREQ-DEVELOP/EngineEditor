using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Aeris.Engine;
using Aeris.Packages;
using Microsoft.Win32;

namespace Aeris.Editor;

public partial class MainWindow : Window
{
    private readonly AtmeraViewport viewport = new();
    private readonly AtmeraViewport gameViewport = new();
    private readonly Stack<string> undo = new();
    private readonly Stack<string> redo = new();
    private string projectRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        "Aeris Projects", "Untitled");
    private Scene scene = new();
    private bool playing;
    private bool updatingInspector;
    private bool dirty;
    private string ScenePath => Path.Combine(projectRoot, "Scenes", "Main.scene.json");

    public MainWindow()
    {
        InitializeComponent();
        viewport.Failed += message => Log(message);
        gameViewport.Failed += message => Log(message);
        ViewportContent.Content = viewport;
        GameViewportContent.Content = gameViewport;
        OpenProject(projectRoot);
        Loaded += (_, _) => DeviceLabel.Text = viewport.DeviceInfo;
    }

    private static Scene Copy(Scene value) => JsonSerializer.Deserialize<Scene>(JsonSerializer.Serialize(value))!;
    private void Remember()
    {
        undo.Push(JsonSerializer.Serialize(scene));
        redo.Clear();
    }
    private void MarkDirty()
    {
        dirty = true;
        Title = $"Aeris Engine - {Path.GetFileName(projectRoot)}*";
    }
    private void Log(string message)
    {
        Status.Text = message;
        ConsoleItems.Items.Add(message);
        ConsoleItems.ScrollIntoView(message);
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
        undo.Clear(); redo.Clear(); dirty = false;
        Title = $"Aeris Engine - {Path.GetFileName(projectRoot)}";
        ProjectLabel.Text = projectRoot;
        RefreshProjectFiles();
        RefreshScene();
        PackageStatus.Text = "Packages are installed only in this project.";
        Log("Project opened");
    }
    private void RefreshProjectFiles()
    {
        ProjectItems.Items.Clear();
        if (File.Exists(ScenePath)) ProjectItems.Items.Add("Scenes/Main.scene.json");
    }
    private void RefreshScene(Guid? selected = null)
    {
        updatingInspector = true;
        Hierarchy.ItemsSource = null;
        Hierarchy.ItemsSource = scene.Objects;
        Hierarchy.SelectedItem = scene.Objects.FirstOrDefault(x => x.Id == selected);
        updatingInspector = false;
        ShowSelection();
        viewport.SetScene(scene);
        if (!playing) gameViewport.SetScene(Copy(scene));
        DeviceLabel.Text = viewport.DeviceInfo;
    }
    private void ShowSelection()
    {
        updatingInspector = true;
        var selected = Hierarchy.SelectedItem as SceneObject;
        Inspector.IsEnabled = selected is not null && !playing;
        if (selected is not null)
        {
            ObjectName.Text = selected.Name;
            PositionX.Text = selected.X.ToString(CultureInfo.InvariantCulture);
            PositionY.Text = selected.Y.ToString(CultureInfo.InvariantCulture);
            PositionZ.Text = selected.Z.ToString(CultureInfo.InvariantCulture);
        }
        updatingInspector = false;
    }

    private bool CanLeaveScene()
    {
        if (!dirty) return true;
        var choice = MessageBox.Show(this, "Save changes to the scene?", "Aeris Engine",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (choice == MessageBoxResult.Cancel) return false;
        if (choice == MessageBoxResult.Yes)
        {
            SaveScene_Click(this, new RoutedEventArgs());
            return !dirty;
        }
        return true;
    }
    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!CanLeaveScene()) e.Cancel = true;
    }
    private void OpenProject_Click(object sender, RoutedEventArgs e)
    {
        if (playing || !CanLeaveScene()) return;
        var dialog = new OpenFolderDialog { Title = "Open Aeris project", InitialDirectory = projectRoot };
        if (dialog.ShowDialog(this) == true) OpenProject(dialog.FolderName);
    }
    private void SaveScene_Click(object sender, RoutedEventArgs e)
    {
        if (playing) return;
        try
        {
            scene.Save(ScenePath);
            dirty = false;
            Title = $"Aeris Engine - {Path.GetFileName(projectRoot)}";
            RefreshProjectFiles();
            Log("Scene saved to " + ScenePath);
        }
        catch (Exception error) { Log(error.Message); }
    }
    private void AddCube_Click(object sender, RoutedEventArgs e)
    {
        if (playing) return;
        Remember();
        var cube = scene.AddCube();
        RefreshScene(cube.Id);
        MarkDirty();
        Log("Cube added");
    }
    private void Duplicate_Click(object sender, RoutedEventArgs e)
    {
        if (playing || Hierarchy.SelectedItem is not SceneObject selected) return;
        Remember();
        var copy = new SceneObject { Name = selected.Name + " (1)", Primitive = selected.Primitive,
            X = selected.X, Y = selected.Y, Z = selected.Z };
        scene.Objects.Add(copy);
        RefreshScene(copy.Id);
        MarkDirty();
        Log("GameObject duplicated");
    }
    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (playing || Hierarchy.SelectedItem is not SceneObject selected) return;
        Remember();
        scene.Objects.Remove(selected);
        RefreshScene();
        MarkDirty();
        Log("GameObject deleted");
    }
    private void Rename_Click(object sender, RoutedEventArgs e)
    {
        if (Hierarchy.SelectedItem is not SceneObject || playing) return;
        ObjectName.Focus();
        ObjectName.SelectAll();
    }
    private void FrameSelected_Click(object sender, RoutedEventArgs e)
    {
        if (Hierarchy.SelectedItem is not SceneObject selected) return;
        viewport.FocusOn(selected);
        PreviewTabs.SelectedIndex = 0;
        Log("Framed " + selected.Name);
    }
    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (playing || undo.Count == 0) return;
        redo.Push(JsonSerializer.Serialize(scene));
        scene = JsonSerializer.Deserialize<Scene>(undo.Pop())!;
        RefreshScene(); MarkDirty(); Log("Undo");
    }
    private void Redo_Click(object sender, RoutedEventArgs e)
    {
        if (playing || redo.Count == 0) return;
        undo.Push(JsonSerializer.Serialize(scene));
        scene = JsonSerializer.Deserialize<Scene>(redo.Pop())!;
        RefreshScene(); MarkDirty(); Log("Redo");
    }
    private void Play_Click(object sender, RoutedEventArgs e)
    {
        playing = !playing;
        if (playing)
        {
            gameViewport.SetScene(Copy(scene));
            PlayButton.Background = new SolidColorBrush(Color.FromRgb(39, 115, 146));
            PreviewTabs.SelectedIndex = 1;
            Hierarchy.IsEnabled = false;
            Inspector.IsEnabled = false;
            Log("Play preview started");
        }
        else
        {
            PlayButton.ClearValue(Button.BackgroundProperty);
            PreviewTabs.SelectedIndex = 0;
            Hierarchy.IsEnabled = true;
            ShowSelection();
            Log("Play preview stopped");
        }
    }
    private void BackendSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DeviceLabel is null || BackendSelector.SelectedItem is not ComboBoxItem item) return;
        var backend = (string)item.Content;
        viewport.SetBackend(backend);
        gameViewport.SetBackend(backend);
        DeviceLabel.Text = viewport.DeviceInfo;
    }
    private void PreviewTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.Source != PreviewTabs || DeviceLabel is null) return;
        DeviceLabel.Text = PreviewTabs.SelectedIndex == 1 ? gameViewport.DeviceInfo : viewport.DeviceInfo;
    }
    private void Hierarchy_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Inspector is null || updatingInspector) return;
        ShowSelection();
    }
    private void Hierarchy_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        for (var node = e.OriginalSource as DependencyObject; node is not null; node = VisualTreeHelper.GetParent(node))
        {
            if (node is ListBoxItem item) { item.IsSelected = true; break; }
            if (node == Hierarchy) break;
        }
    }
    private void InspectorField_LostFocus(object sender, RoutedEventArgs e) => CommitInspector();
    private void CommitInspector()
    {
        if (updatingInspector || playing || Hierarchy.SelectedItem is not SceneObject selected) return;
        if (!double.TryParse(PositionX.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ||
            !double.TryParse(PositionY.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) ||
            !double.TryParse(PositionZ.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var z) ||
            !double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z))
        {
            Log("Position must contain finite numbers (use . for decimals).");
            return;
        }
        var name = string.IsNullOrWhiteSpace(ObjectName.Text) ? "Cube" : ObjectName.Text.Trim();
        if (selected.Name == name && selected.X == x && selected.Y == y && selected.Z == z) return;
        Remember();
        selected.Name = name; selected.X = x; selected.Y = y; selected.Z = z;
        RefreshScene(selected.Id);
        MarkDirty();
        Log("Transform updated");
    }
    private void ProjectItems_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (!playing && ProjectItems.SelectedItem is not null && CanLeaveScene()) OpenProject(projectRoot);
    }
    private void ShowScene_Click(object sender, RoutedEventArgs e) => PreviewTabs.SelectedIndex = 0;
    private void ShowGame_Click(object sender, RoutedEventArgs e) => PreviewTabs.SelectedIndex = 1;
    private void ShowProject_Click(object sender, RoutedEventArgs e) => BottomTabs.SelectedIndex = 0;
    private void ShowConsole_Click(object sender, RoutedEventArgs e) => BottomTabs.SelectedIndex = 1;
    private void ShowPackages_Click(object sender, RoutedEventArgs e) => BottomTabs.SelectedIndex = 2;
    private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        var shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        if (ctrl && e.Key == Key.S) SaveScene_Click(sender, e);
        else if (ctrl && e.Key == Key.P) Play_Click(sender, e);
        else if (ctrl && e.Key == Key.D && Keyboard.FocusedElement is not TextBox) Duplicate_Click(sender, e);
        else if (ctrl && e.Key == Key.Z && Keyboard.FocusedElement is not TextBox)
        {
            if (shift) Redo_Click(sender, e); else Undo_Click(sender, e);
        }
        else if (ctrl && e.Key == Key.D1) PreviewTabs.SelectedIndex = 0;
        else if (ctrl && e.Key == Key.D2) PreviewTabs.SelectedIndex = 1;
        else if (ctrl && e.Key == Key.D5) BottomTabs.SelectedIndex = 0;
        else if (ctrl && shift && e.Key == Key.C) BottomTabs.SelectedIndex = 1;
        else if (e.Key == Key.Delete && Keyboard.FocusedElement is not TextBox) Delete_Click(sender, e);
        else if (e.Key == Key.F2) Rename_Click(sender, e);
        else if (e.Key == Key.F && Keyboard.FocusedElement is not TextBox) FrameSelected_Click(sender, e);
        else if (e.Key == Key.Enter && Keyboard.FocusedElement is TextBox box && Inspector.IsEnabled)
        {
            CommitInspector();
            Hierarchy.Focus();
        }
        else return;
        e.Handled = true;
    }
    private async Task Install(PackageSpec package)
    {
        PackageStatus.Text = $"Downloading {package.Component} {package.Version}…";
        try
        {
            var path = await PackageInstaller.InstallAsync(projectRoot, package);
            PackageStatus.Text = "Installed: " + path;
            Log("Installed " + package.Component);
        }
        catch (Exception error) { PackageStatus.Text = error.Message; Log(error.Message); }
    }
    private async void InstallBloom_Click(object sender, RoutedEventArgs e) =>
        await Install(PackageSpec.Bloom("0.1.0"));
    private async void InstallModuleFramework_Click(object sender, RoutedEventArgs e) =>
        await Install(PackageSpec.ModuleFramework("0.1.0"));
    private async void InstallEnginePlugin_Click(object sender, RoutedEventArgs e)
    {
        try { await Install(PackageSpec.EnginePlugin(PluginId.Text.Trim(), PluginVersion.Text.Trim())); }
        catch (Exception error) { PackageStatus.Text = error.Message; Log(error.Message); }
    }
}
