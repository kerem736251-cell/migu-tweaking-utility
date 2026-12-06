using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using Migu.Core;

namespace Migu.App.Ui;

/// <summary>Monochrome premium theme: near-black surfaces, white accents, hairline borders.</summary>
public static class Theme
{
    static SolidColorBrush B(uint argb)
    {
        var b = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        b.Freeze();
        return b;
    }

    // Pure black surfaces with white neon accents.
    public static readonly SolidColorBrush Bg = B(0xFF050505);
    public static readonly SolidColorBrush Bg2 = B(0xFF0A0A0A);
    public static readonly SolidColorBrush Sidebar = B(0xFF070707);
    public static readonly SolidColorBrush Surface = B(0xFF0E0E0E);
    public static readonly SolidColorBrush Surface2 = B(0xFF141414);
    public static readonly SolidColorBrush Surface3 = B(0xFF1B1B1B);
    public static readonly SolidColorBrush Surface4 = B(0xFF242424);
    public static readonly SolidColorBrush Line = B(0x12FFFFFF);
    public static readonly SolidColorBrush Line2 = B(0x1FFFFFFF);
    public static readonly SolidColorBrush Line3 = B(0x33FFFFFF);
    public static readonly SolidColorBrush Text = B(0xFFF3F3F3);
    public static readonly SolidColorBrush Text2 = B(0xFFB5B5B5);
    public static readonly SolidColorBrush Muted = B(0xFF7D7D7D);
    public static readonly SolidColorBrush Dim = B(0xFF4F4F4F);
    public static readonly SolidColorBrush White = B(0xFFFFFFFF);
    public static readonly SolidColorBrush Black = B(0xFF000000);
    public static readonly SolidColorBrush Warn = B(0xFFD9C27A);
    public static readonly SolidColorBrush WarnBg = B(0x14D9C27A);
    public static readonly SolidColorBrush Err = B(0xFFE07A7A);
    public static readonly SolidColorBrush ErrBg = B(0x16E07A7A);
    public static readonly SolidColorBrush Hover = B(0x0AFFFFFF);
    public static readonly SolidColorBrush Transparent = B(0x00000000);
    public static readonly SolidColorBrush CloseRed = B(0xFFC42B1C);

    // Shine: cards are lit from the top (lighter top edge and a soft vertical gradient), like brushed glass.
    public static readonly Brush CardBg = Grad(0xFF141417, 0xFF0B0B0D);
    public static readonly Brush Edge = Grad(0x2EFFFFFF, 0x0AFFFFFF);
    public static readonly Brush EdgeHover = Grad(0x66FFFFFF, 0x1AFFFFFF);
    public static readonly Brush HeroBg = new Func<Brush>(() => { var b = new LinearGradientBrush(Color.FromRgb(0x1E, 0x1E, 0x22), Color.FromRgb(0x0D, 0x0D, 0x0F), new Point(0, 0), new Point(1, 1)); b.Freeze(); return b; })();

    static Brush Grad(uint top, uint bottom)
    {
        static Color C(uint v) => Color.FromArgb((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
        var b = new LinearGradientBrush(C(top), C(bottom), 90);
        b.Freeze();
        return b;
    }

    public static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily Display = new("Segoe UI Variable Display, Segoe UI");
    public static readonly FontFamily Mono = new("Cascadia Mono, Consolas");

    public static readonly CornerRadius Radius = new(14);
    public static readonly CornerRadius RadiusSm = new(10);

    // Type scale: 24 page title, 15 section, 13 body, 12 secondary, 11 labels.
    public const double FsTitle = 24, FsSection = 15, FsBody = 13, FsSmall = 12, FsLabel = 11;

    public static bool Animations => SettingsStore.Current.Animations;

    // Scrollbars and tooltips need control templates; they are parsed once at startup. If parsing ever failed,
    // the app keeps working with the default templates.
    const string Xaml = """
        <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <Style x:Key="MiguThumb" TargetType="Thumb">
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="Thumb">
                  <Border x:Name="b" CornerRadius="3" Background="#262626" Margin="3" />
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="Background" Value="#383838" /></Trigger>
                    <Trigger Property="IsDragging" Value="True"><Setter TargetName="b" Property="Background" Value="#4A4A4A" /></Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>
          <Style TargetType="ScrollBar">
            <Setter Property="Background" Value="Transparent" />
            <Setter Property="Width" Value="10" />
            <Setter Property="MinWidth" Value="10" />
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="ScrollBar">
                  <Grid Background="Transparent">
                    <Track x:Name="PART_Track" IsDirectionReversed="True">
                      <Track.Thumb><Thumb Style="{StaticResource MiguThumb}" /></Track.Thumb>
                    </Track>
                  </Grid>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
            <Style.Triggers>
              <Trigger Property="Orientation" Value="Horizontal">
                <Setter Property="Width" Value="Auto" />
                <Setter Property="MinWidth" Value="0" />
                <Setter Property="Height" Value="10" />
                <Setter Property="MinHeight" Value="10" />
                <Setter Property="Template">
                  <Setter.Value>
                    <ControlTemplate TargetType="ScrollBar">
                      <Grid Background="Transparent">
                        <Track x:Name="PART_Track" IsDirectionReversed="False">
                          <Track.Thumb><Thumb Style="{StaticResource MiguThumb}" /></Track.Thumb>
                        </Track>
                      </Grid>
                    </ControlTemplate>
                  </Setter.Value>
                </Setter>
              </Trigger>
            </Style.Triggers>
          </Style>
          <Style TargetType="ToolTip">
            <Setter Property="Foreground" Value="#F3F3F3" />
            <Setter Property="FontSize" Value="12" />
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="ToolTip">
                  <Border Background="#1B1B1B" BorderBrush="#33FFFFFF" BorderThickness="1" CornerRadius="8" Padding="10,6">
                    <ContentPresenter />
                  </Border>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>
        </ResourceDictionary>
        """;

    public static void Apply(Application app)
    {
        try { app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(Xaml)); }
        catch (Exception e) { Log.Write(LogLevel.Warning, "system", "Theme templates could not be loaded", details: e.Message); }
    }
}
