using System.ComponentModel;
using Noonloaf.Core;
using Noonloaf.ViewModels;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace Noonloaf;

public sealed partial class MainPage : Page, INotifyPropertyChanged
{
    private const string SavedRoom = "room";
    private static readonly SolidColorBrush Dark = new(Windows.UI.Color.FromArgb(255, 0x2B, 0x23, 0x20));
    private static readonly SolidColorBrush Light = new(Windows.UI.Color.FromArgb(255, 0xFF, 0xFB, 0xF4));
    private readonly YearLight _year = new();

    public MainPage()
    {
        Vm = new RoomViewModel(RoomCode.Decode(Link.Incoming), RoomCode.Decode(ApplicationData.Current.LocalSettings.Values[SavedRoom] as string));
        InitializeComponent();
        Stage.ViewModel = Vm;
        Stage.ListenOn(StageHands);
        YearPicture.ListenOn(YearHands);
        Day.Attach(Vm, _year);
        Months.Attach(Vm, _year);
        YearPicture.Attach(Vm, _year);
        JuneView.Attach(Vm, _year);
        DecemberView.Attach(Vm, _year);
        JuneView.Yaw = DecemberView.Yaw = () => Stage.Yaw;
        Vm.RoomSwapped += Stage.LookAtLight;
        Vm.SceneChanged += () => PropertyChanged?.Invoke(this, new(nameof(SkyInk)));
        Vm.RoomChanged += () =>
        {
            ApplicationData.Current.LocalSettings.Values[SavedRoom] = Vm.Code;
            _year.Fill(Vm.Room, Vm.Date.Year);
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public RoomViewModel Vm { get; }

    /// <summary>Text over the sky turns light after dusk.</summary>
    public SolidColorBrush SkyInk => Vm.Sun.AltitudeDeg < -3 ? Light : Dark;

    private Visibility Shown(string text) => text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    private void OnTab(object sender, RoutedEventArgs e)
    {
        if (RoomPage is null) return; // still loading
        foreach (var (tab, page) in new (RadioButton, StackPanel)[] { (NapsTab, NapsPage), (YearTab, YearPage), (ThingsTab, ThingsPage), (RoomTab, RoomPage) })
            page.Visibility = tab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        Scroller.ChangeView(null, 0, null, true);
    }

    private void OnNap(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is NapRow row) Vm.Minute = (row.Start + row.End) / 2.0;
    }

    private void OnImprove(object sender, RoutedEventArgs e) => Vm.ImproveCommand.Execute((sender as FrameworkElement)?.Tag as Thing);

    private void OnCity(object sender, SelectionChangedEventArgs e)
    {
        if (Cities.SelectedItem is string city) Vm.PlaceName = city;
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        var package = new DataPackage();
        package.SetText(Link.For(Vm.Code));
        Clipboard.SetContent(package);
        CodeBox.Text = Link.For(Vm.Code);
        Vm.ShareStatus = "Link copied.";
    }

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        Vm.Load(CodeBox.Text);
    }
}
