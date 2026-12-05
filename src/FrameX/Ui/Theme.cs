using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace FrameX.Ui
{
    /// <summary>
    /// ธีม Liquid Glass + animation แบบ iOS
    /// ฟอนต์: Inter (ใกล้เคียง SF Pro) + Noto Sans Thai (ไทยไม่มีหัว ใกล้เคียง SF Thai) — ฝังใน exe, license OFL (Resources/Fonts/*-OFL.txt)
    /// </summary>
    public static class Theme
    {
        public static readonly Brush Bg = A(0x00, 0, 0, 0);
        public static readonly Brush Panel = A(0x10, 255, 255, 255);
        public static readonly Brush Panel2 = A(0x1C, 255, 255, 255);
        public static readonly Brush Inset = A(0x2A, 0, 0, 0);
        public static readonly Brush Line = Glass.Rim(0x50, 0x20);
        public static readonly SolidColorBrush Text = B("#FFFFFF"), Muted = B("#C8C8D2"), Accent = B("#FF3B3B"), AccentDark = B("#B3000C"),
            Low = B("#30D158"), Medium = B("#FFD60A"), High = B("#FF453A"), Info = B("#64D2FF"), Dry = B("#5AC8FA");

        /// <summary>ฟอนต์ที่ฝังไว้ (ตัวอักษรไทยตกไปที่ Noto Sans Thai อัตโนมัติ) — ถ้าโหลดไม่ได้ใช้ฟอนต์ของระบบ</summary>
        public static readonly FontFamily Font = LoadFont();

        private static FontFamily LoadFont()
        {
            try { return new FontFamily(new Uri("pack://application:,,,/"), "./Resources/Fonts/#Inter, ./Resources/Fonts/#Noto Sans Thai, Segoe UI, Leelawadee UI"); }
            catch { return new FontFamily("Segoe UI Variable Text, Segoe UI, Leelawadee UI"); }
        }

        private static System.Windows.Media.Imaging.BitmapImage _logo;

        /// <summary>โลโก้ FrameX (PNG พื้นใส ฝังใน exe)</summary>
        public static ImageSource Logo
        {
            get
            {
                if (_logo != null) return _logo;
                try
                {
                    var b = new System.Windows.Media.Imaging.BitmapImage();
                    b.BeginInit(); b.UriSource = new Uri("pack://application:,,,/Resources/logo.png"); b.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; b.EndInit();
                    b.Freeze();
                    return _logo = b;
                }
                catch { return null; }
            }
        }

        public static SolidColorBrush B(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        private static Brush A(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }

        public static SolidColorBrush Risk(string r) => r == "High" ? High : r == "Medium" ? Medium : Low;

        // spring แบบ iOS ใน XAML = BackEase EaseOut (เด้งเกินเล็กน้อยแล้วเข้าที่)
        private const string Xaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <SolidColorBrush x:Key='Text' Color='#FFFFFF'/>
  <SolidColorBrush x:Key='Muted' Color='#C8C8D2'/>
  <SolidColorBrush x:Key='Accent' Color='#FF3B3B'/>

  <!-- กรอบโฟกัสตอนใช้คีย์บอร์ด (Tab) — ขึ้นเฉพาะเมื่อเลื่อนด้วยคีย์บอร์ด ไม่ขึ้นตอนคลิกเมาส์ -->
  <Style x:Key='FocusPill'><Setter Property='Control.Template'><Setter.Value><ControlTemplate>
    <Border CornerRadius='19' BorderBrush='#FFFF7A7A' BorderThickness='2' Margin='-3' SnapsToDevicePixels='True'/>
  </ControlTemplate></Setter.Value></Setter></Style>
  <Style x:Key='FocusSide'><Setter Property='Control.Template'><Setter.Value><ControlTemplate>
    <Border CornerRadius='12' BorderBrush='#FFFF7A7A' BorderThickness='2' Margin='6,-1,6,-1' SnapsToDevicePixels='True'/>
  </ControlTemplate></Setter.Value></Setter></Style>
  <Style x:Key='FocusSwitch'><Setter Property='Control.Template'><Setter.Value><ControlTemplate>
    <Border CornerRadius='16' BorderBrush='#FFFF7A7A' BorderThickness='2' Margin='-4' SnapsToDevicePixels='True'/>
  </ControlTemplate></Setter.Value></Setter></Style>
  <Style x:Key='FocusBox'><Setter Property='Control.Template'><Setter.Value><ControlTemplate>
    <Border CornerRadius='12' BorderBrush='#FFFF7A7A' BorderThickness='2' Margin='-3' SnapsToDevicePixels='True'/>
  </ControlTemplate></Setter.Value></Setter></Style>
  <Style x:Key='FocusRow'><Setter Property='Control.Template'><Setter.Value><ControlTemplate>
    <Border CornerRadius='20' BorderBrush='#FFFF7A7A' BorderThickness='2' Margin='-2' SnapsToDevicePixels='True'/>
  </ControlTemplate></Setter.Value></Setter></Style>
  <LinearGradientBrush x:Key='GlassFill' StartPoint='0,0' EndPoint='1,1'><GradientStop Color='#26FFFFFF' Offset='0'/><GradientStop Color='#10FFFFFF' Offset='1'/></LinearGradientBrush>
  <LinearGradientBrush x:Key='GlassHover' StartPoint='0,0' EndPoint='1,1'><GradientStop Color='#3CFFFFFF' Offset='0'/><GradientStop Color='#1EFFFFFF' Offset='1'/></LinearGradientBrush>
  <SolidColorBrush x:Key='Inset' Color='#2A000000'/>
  <LinearGradientBrush x:Key='Rim' StartPoint='0,0' EndPoint='1,1'>
    <GradientStop Color='#A0FFFFFF' Offset='0'/><GradientStop Color='#28FFFFFF' Offset='0.25'/><GradientStop Color='#0AFFFFFF' Offset='0.5'/><GradientStop Color='#20FFFFFF' Offset='0.8'/><GradientStop Color='#70FFFFFF' Offset='1'/>
  </LinearGradientBrush>
  <LinearGradientBrush x:Key='AccentGlass' StartPoint='0,0' EndPoint='0,1'>
    <GradientStop Color='#FFFF4D4D' Offset='0'/><GradientStop Color='#FFD10A14' Offset='1'/>
  </LinearGradientBrush>
  <BackEase x:Key='Spring' EasingMode='EaseOut' Amplitude='0.45'/>
  <CubicEase x:Key='Out' EasingMode='EaseOut'/>

  <Style TargetType='{x:Type TextBlock}'>
    <Setter Property='Foreground' Value='{StaticResource Text}'/>
  </Style>

  <!-- ปุ่มแคปซูลกระจก: กดแล้วยุบ 0.95 ปล่อยแล้วเด้งกลับแบบ spring -->
  <Style TargetType='{x:Type Button}'>
    <Setter Property='Foreground' Value='{StaticResource Text}'/>
    <Setter Property='Background' Value='{StaticResource GlassFill}'/>
    <Setter Property='BorderBrush' Value='{StaticResource Rim}'/>
    <Setter Property='Padding' Value='16,7'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='FocusVisualStyle' Value='{StaticResource FocusPill}'/>
    <Setter Property='RenderTransformOrigin' Value='0.5,0.5'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='{x:Type Button}'>
          <Grid x:Name='root' RenderTransformOrigin='0.5,0.5'>
            <Grid.RenderTransform><ScaleTransform x:Name='sc' ScaleX='1' ScaleY='1'/></Grid.RenderTransform>
            <Border x:Name='bd' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='17' Padding='{TemplateBinding Padding}'>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
            </Border>
            <Border x:Name='hl' CornerRadius='16' Margin='1' IsHitTestVisible='False' Opacity='0.55'>
              <Border.Background>
                <LinearGradientBrush StartPoint='0,0' EndPoint='0,1'>
                  <GradientStop Color='#24FFFFFF' Offset='0'/><GradientStop Color='#00FFFFFF' Offset='0.55'/>
                </LinearGradientBrush>
              </Border.Background>
            </Border>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Trigger.EnterActions><BeginStoryboard><Storyboard>
                <DoubleAnimation Storyboard.TargetName='hl' Storyboard.TargetProperty='Opacity' To='1' Duration='0:0:0.18'/>
              </Storyboard></BeginStoryboard></Trigger.EnterActions>
              <Trigger.ExitActions><BeginStoryboard><Storyboard>
                <DoubleAnimation Storyboard.TargetName='hl' Storyboard.TargetProperty='Opacity' To='0.55' Duration='0:0:0.25'/>
              </Storyboard></BeginStoryboard></Trigger.ExitActions>
            </Trigger>
            <Trigger Property='IsPressed' Value='True'>
              <Trigger.EnterActions><BeginStoryboard><Storyboard>
                <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleX' To='0.94' Duration='0:0:0.09' EasingFunction='{StaticResource Out}'/>
                <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleY' To='0.94' Duration='0:0:0.09' EasingFunction='{StaticResource Out}'/>
              </Storyboard></BeginStoryboard></Trigger.EnterActions>
              <Trigger.ExitActions><BeginStoryboard><Storyboard>
                <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleX' To='1' Duration='0:0:0.42' EasingFunction='{StaticResource Spring}'/>
                <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleY' To='1' Duration='0:0:0.42' EasingFunction='{StaticResource Spring}'/>
              </Storyboard></BeginStoryboard></Trigger.ExitActions>
            </Trigger>
            <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key='AccentButton' TargetType='{x:Type Button}' BasedOn='{StaticResource {x:Type Button}}'>
    <Setter Property='Effect'><Setter.Value><DropShadowEffect Color='#FF1A1A' BlurRadius='22' ShadowDepth='0' Opacity='0.6'/></Setter.Value></Setter>
    <Setter Property='BorderBrush' Value='#B0FFFFFF'/>
    <Setter Property='Background' Value='{StaticResource AccentGlass}'/>
    <Setter Property='Foreground' Value='#FFFFFF'/>
    <Setter Property='FontWeight' Value='SemiBold'/>
  </Style>

  <!-- การ์ดที่กดได้ (หน้าเครื่องมือ) — เนื้อหาชิดซ้าย เต็มกว้าง -->
  <Style x:Key='CardButton' TargetType='{x:Type Button}'>
    <Setter Property='Foreground' Value='{StaticResource Text}'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='HorizontalContentAlignment' Value='Stretch'/>
    <Setter Property='FocusVisualStyle' Value='{StaticResource FocusBox}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='{x:Type Button}'>
          <Border x:Name='bd' CornerRadius='16' Background='#7A1E2030' BorderBrush='#38FFFFFF' BorderThickness='1' Padding='14,12'>
            <ContentPresenter HorizontalAlignment='Stretch' VerticalAlignment='Center'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bd' Property='Background' Value='#A0343646'/><Setter TargetName='bd' Property='BorderBrush' Value='#70FFFFFF'/></Trigger>
            <Trigger Property='IsPressed' Value='True'><Setter TargetName='bd' Property='Background' Value='#C0402A30'/></Trigger>
            <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- ปุ่มกลมแบบลูกแก้ว (ไม่ได้ใช้ในหน้าหลักแล้ว คงไว้ให้หน้าอื่น) -->
  <Style x:Key='RoundButton' TargetType='{x:Type Button}' BasedOn='{StaticResource AccentButton}'/>

  <!-- segmented control: เลือกแล้วเม็ดกระจกค่อย ๆ ขยายเข้าที่แบบ spring -->
  <Style x:Key='Tab' TargetType='{x:Type RadioButton}'>
    <Setter Property='Foreground' Value='{StaticResource Muted}'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='FocusVisualStyle' Value='{StaticResource FocusPill}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='{x:Type RadioButton}'>
          <Grid>
            <Border x:Name='pill' CornerRadius='15' BorderThickness='1' BorderBrush='{StaticResource Rim}' Background='{StaticResource GlassHover}' Opacity='0' RenderTransformOrigin='0.5,0.5'>
              <Border.RenderTransform><ScaleTransform x:Name='ps' ScaleX='0.85' ScaleY='0.85'/></Border.RenderTransform>
            </Border>
            <Border x:Name='bd' Background='Transparent' CornerRadius='15' Padding='16,6'>
              <ContentPresenter HorizontalAlignment='Center'/>
            </Border>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter Property='Foreground' Value='{StaticResource Text}'/></Trigger>
            <Trigger Property='IsChecked' Value='True'>
              <Setter Property='Foreground' Value='{StaticResource Text}'/>
              <Setter Property='FontWeight' Value='SemiBold'/>
              <Trigger.EnterActions><BeginStoryboard><Storyboard>
                <DoubleAnimation Storyboard.TargetName='pill' Storyboard.TargetProperty='Opacity' To='1' Duration='0:0:0.2'/>
                <DoubleAnimation Storyboard.TargetName='ps' Storyboard.TargetProperty='ScaleX' To='1' Duration='0:0:0.45' EasingFunction='{StaticResource Spring}'/>
                <DoubleAnimation Storyboard.TargetName='ps' Storyboard.TargetProperty='ScaleY' To='1' Duration='0:0:0.45' EasingFunction='{StaticResource Spring}'/>
              </Storyboard></BeginStoryboard></Trigger.EnterActions>
              <Trigger.ExitActions><BeginStoryboard><Storyboard>
                <DoubleAnimation Storyboard.TargetName='pill' Storyboard.TargetProperty='Opacity' To='0' Duration='0:0:0.18'/>
                <DoubleAnimation Storyboard.TargetName='ps' Storyboard.TargetProperty='ScaleX' To='0.85' Duration='0:0:0.18'/>
                <DoubleAnimation Storyboard.TargetName='ps' Storyboard.TargetProperty='ScaleY' To='0.85' Duration='0:0:0.18'/>
              </Storyboard></BeginStoryboard></Trigger.ExitActions>
            </Trigger>
            <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- รายการใน sidebar -->
  <Style x:Key='SideItem' TargetType='{x:Type RadioButton}'>
    <Setter Property='Foreground' Value='{StaticResource Text}'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='FocusVisualStyle' Value='{StaticResource FocusSide}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='{x:Type RadioButton}'>
          <Grid Margin='8,1'>
            <Border x:Name='hov' CornerRadius='11' Background='#14FFFFFF' Opacity='0'/>
            <Border x:Name='sel' CornerRadius='11' Background='#2AFFFFFF' BorderBrush='{StaticResource Rim}' BorderThickness='1' Opacity='0'/>
            <Border Padding='12,8' Background='Transparent'><ContentPresenter/></Border>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Trigger.EnterActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='hov' Storyboard.TargetProperty='Opacity' To='1' Duration='0:0:0.15'/></Storyboard></BeginStoryboard></Trigger.EnterActions>
              <Trigger.ExitActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='hov' Storyboard.TargetProperty='Opacity' To='0' Duration='0:0:0.25'/></Storyboard></BeginStoryboard></Trigger.ExitActions>
            </Trigger>
            <Trigger Property='IsChecked' Value='True'>
              <Trigger.EnterActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='sel' Storyboard.TargetProperty='Opacity' To='1' Duration='0:0:0.22'/></Storyboard></BeginStoryboard></Trigger.EnterActions>
              <Trigger.ExitActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='sel' Storyboard.TargetProperty='Opacity' To='0' Duration='0:0:0.22'/></Storyboard></BeginStoryboard></Trigger.ExitActions>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- CheckBox = สวิตช์ iOS: ปุ่มกลมเลื่อนแบบ spring, ยืดออกตอนกดค้าง, สีพื้นค่อย ๆ เปลี่ยน -->
  <Style TargetType='{x:Type CheckBox}'>
    <Setter Property='Foreground' Value='{StaticResource Text}'/>
    <Setter Property='VerticalAlignment' Value='Center'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='FocusVisualStyle' Value='{StaticResource FocusSwitch}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='{x:Type CheckBox}'>
          <StackPanel Orientation='Horizontal' Background='Transparent'>
            <Grid Width='44' Height='26' VerticalAlignment='Center'>
              <Border CornerRadius='13' Background='#30FFFFFF' BorderBrush='#38FFFFFF' BorderThickness='1'/>
              <Border x:Name='on' CornerRadius='13' Background='{StaticResource AccentGlass}' BorderBrush='#80FFFFFF' BorderThickness='1' Opacity='0'/>
              <Border x:Name='knob' Width='22' Height='22' CornerRadius='11' HorizontalAlignment='Left' Margin='2,0,0,0' Background='#FFFFFFFF' RenderTransformOrigin='0,0.5'>
                <Border.RenderTransform>
                  <TransformGroup><ScaleTransform x:Name='ks' ScaleX='1'/><TranslateTransform x:Name='kt' X='0'/></TransformGroup>
                </Border.RenderTransform>
                <Border.Effect><DropShadowEffect BlurRadius='6' ShadowDepth='1.5' Opacity='0.35'/></Border.Effect>
              </Border>
            </Grid>
            <ContentPresenter Margin='10,0,0,0' VerticalAlignment='Center'/>
          </StackPanel>
          <ControlTemplate.Triggers>
            <Trigger Property='IsChecked' Value='True'>
              <Trigger.EnterActions><BeginStoryboard><Storyboard>
                <DoubleAnimation Storyboard.TargetName='kt' Storyboard.TargetProperty='X' To='18' Duration='0:0:0.42' EasingFunction='{StaticResource Spring}'/>
                <DoubleAnimation Storyboard.TargetName='on' Storyboard.TargetProperty='Opacity' To='1' Duration='0:0:0.22'/>
              </Storyboard></BeginStoryboard></Trigger.EnterActions>
              <Trigger.ExitActions><BeginStoryboard><Storyboard>
                <DoubleAnimation Storyboard.TargetName='kt' Storyboard.TargetProperty='X' To='0' Duration='0:0:0.42' EasingFunction='{StaticResource Spring}'/>
                <DoubleAnimation Storyboard.TargetName='on' Storyboard.TargetProperty='Opacity' To='0' Duration='0:0:0.22'/>
              </Storyboard></BeginStoryboard></Trigger.ExitActions>
            </Trigger>
            <Trigger Property='IsPressed' Value='True'>
              <Trigger.EnterActions><BeginStoryboard><Storyboard>
                <DoubleAnimation Storyboard.TargetName='ks' Storyboard.TargetProperty='ScaleX' To='1.22' Duration='0:0:0.15' EasingFunction='{StaticResource Out}'/>
              </Storyboard></BeginStoryboard></Trigger.EnterActions>
              <Trigger.ExitActions><BeginStoryboard><Storyboard>
                <DoubleAnimation Storyboard.TargetName='ks' Storyboard.TargetProperty='ScaleX' To='1' Duration='0:0:0.3' EasingFunction='{StaticResource Spring}'/>
              </Storyboard></BeginStoryboard></Trigger.ExitActions>
            </Trigger>
            <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- ช่องติ๊ก (สี่เหลี่ยม) = 'เลือก' เฉย ๆ ยังไม่แก้เครื่อง — คนละแบบกับสวิตช์ที่ทำทันที -->
  <Style x:Key='Tick' TargetType='{x:Type CheckBox}'>
    <Setter Property='Foreground' Value='{StaticResource Text}'/>
    <Setter Property='VerticalAlignment' Value='Center'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='FocusVisualStyle' Value='{StaticResource FocusBox}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='{x:Type CheckBox}'>
          <StackPanel Orientation='Horizontal' Background='Transparent'>
            <Grid Width='22' Height='22' VerticalAlignment='Center'>
              <Border x:Name='box' CornerRadius='7' Background='#22FFFFFF' BorderBrush='#70FFFFFF' BorderThickness='1.5'/>
              <Border x:Name='on' CornerRadius='7' Background='{StaticResource AccentGlass}' BorderBrush='#90FFFFFF' BorderThickness='1' Opacity='0'/>
              <Path x:Name='mark' Data='M 5.5,11.5 L 9.5,15.5 L 16.5,7' Stroke='White' StrokeThickness='2.4' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' Opacity='0'/>
            </Grid>
            <ContentPresenter Margin='9,0,0,0' VerticalAlignment='Center'/>
          </StackPanel>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='box' Property='BorderBrush' Value='#C0FFFFFF'/></Trigger>
            <Trigger Property='IsChecked' Value='True'>
              <Setter TargetName='mark' Property='Opacity' Value='1'/>
              <Trigger.EnterActions><BeginStoryboard><Storyboard>
                <DoubleAnimation Storyboard.TargetName='on' Storyboard.TargetProperty='Opacity' To='1' Duration='0:0:0.15'/>
              </Storyboard></BeginStoryboard></Trigger.EnterActions>
              <Trigger.ExitActions><BeginStoryboard><Storyboard>
                <DoubleAnimation Storyboard.TargetName='on' Storyboard.TargetProperty='Opacity' To='0' Duration='0:0:0.15'/>
              </Storyboard></BeginStoryboard></Trigger.ExitActions>
            </Trigger>
            <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.35'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- ช่องกรอก -->
  <Style TargetType='{x:Type TextBox}'>
    <Setter Property='Foreground' Value='{StaticResource Text}'/>
    <Setter Property='Background' Value='{StaticResource Inset}'/>
    <Setter Property='BorderBrush' Value='#30FFFFFF'/>
    <Setter Property='CaretBrush' Value='{StaticResource Accent}'/>
    <Setter Property='SelectionBrush' Value='{StaticResource Accent}'/>
    <Setter Property='Padding' Value='10,7'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='{x:Type TextBox}'>
          <Border x:Name='bd' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='11'>
            <!-- ไม่ใส่ Margin={TemplateBinding Padding}: WPF ใส่ Padding ให้ PART_ContentHost เองแล้ว (ใส่ซ้ำ = ระยะซ้ายเป็น 2 เท่า, caret ไม่ตรง placeholder) -->
            <ScrollViewer x:Name='PART_ContentHost'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='bd' Property='BorderBrush' Value='{StaticResource Accent}'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- scrollbar บางแบบ macOS -->
  <Style x:Key='ThumbStyle' TargetType='{x:Type Thumb}'>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='{x:Type Thumb}'>
          <Border x:Name='t' CornerRadius='4' Background='#40FFFFFF'/>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='t' Property='Background' Value='#90FFFFFF'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType='{x:Type ScrollBar}'>
    <Setter Property='Width' Value='8'/>
    <Setter Property='MinWidth' Value='8'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='{x:Type ScrollBar}'>
          <Track x:Name='PART_Track' IsDirectionReversed='True' Margin='0,4'>
            <Track.Thumb><Thumb Style='{StaticResource ThumbStyle}'/></Track.Thumb>
          </Track>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
    <Style.Triggers>
      <Trigger Property='Orientation' Value='Horizontal'>
        <Setter Property='Width' Value='Auto'/>
        <Setter Property='Height' Value='8'/>
        <Setter Property='Template'>
          <Setter.Value>
            <ControlTemplate TargetType='{x:Type ScrollBar}'>
              <Track x:Name='PART_Track' Margin='4,0'>
                <Track.Thumb><Thumb Style='{StaticResource ThumbStyle}'/></Track.Thumb>
              </Track>
            </ControlTemplate>
          </Setter.Value>
        </Setter>
      </Trigger>
    </Style.Triggers>
  </Style>

  <!-- เมนูกระจกมืด (แทนเมนูขาวของ Windows) — มีชุดเดียว ห้ามประกาศซ้ำ (key ซ้ำ = โปรแกรมเปิดไม่ขึ้น) -->
  <SolidColorBrush x:Key='MenuBg' Color='#F21C1E29'/>
  <Style TargetType='{x:Type ContextMenu}'>
    <Setter Property='Foreground' Value='{StaticResource Text}'/>
    <Setter Property='HasDropShadow' Value='False'/>
    <Setter Property='OverridesDefaultStyle' Value='True'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='{x:Type ContextMenu}'>
          <Border Margin='0,0,14,14' CornerRadius='14' Background='{StaticResource MenuBg}' BorderBrush='{StaticResource Rim}' BorderThickness='1' Padding='6'>
            <Border.Effect><DropShadowEffect BlurRadius='22' ShadowDepth='6' Direction='270' Opacity='0.55'/></Border.Effect>
            <!-- เลื่อนได้เมื่อสูงเกินจอ (ใช้กับเมนูคลิกขวาของแถว) -->
            <ScrollViewer VerticalScrollBarVisibility='Auto' CanContentScroll='False' MaxHeight='{Binding Source={x:Static SystemParameters.WorkArea}, Path=Height}'>
              <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>
            </ScrollViewer>
          </Border>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType='{x:Type Separator}'>
    <Setter Property='OverridesDefaultStyle' Value='True'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='{x:Type Separator}'>
          <Border Height='1' Margin='10,5' Background='#22FFFFFF'/>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType='{x:Type MenuItem}'>
    <Setter Property='Foreground' Value='{StaticResource Text}'/>
    <Setter Property='OverridesDefaultStyle' Value='True'/>
    <Setter Property='MinWidth' Value='240'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='{x:Type MenuItem}'>
          <Grid>
            <Border x:Name='bd' CornerRadius='9' Padding='12,7' Background='Transparent'>
              <DockPanel>
                <TextBlock x:Name='arrow' DockPanel.Dock='Right' Text='›' FontSize='15' Margin='18,-2,0,0' Foreground='{StaticResource Muted}' Visibility='Collapsed'/>
                <ContentPresenter ContentSource='Header' RecognizesAccessKey='False' VerticalAlignment='Center'/>
              </DockPanel>
            </Border>
            <Popup x:Name='PART_Popup' Placement='Right' HorizontalOffset='2' VerticalOffset='-7' IsOpen='{Binding IsSubmenuOpen, RelativeSource={RelativeSource TemplatedParent}}' AllowsTransparency='True' Focusable='False' PopupAnimation='Fade'>
              <Border Margin='0,0,14,14' CornerRadius='14' Background='{StaticResource MenuBg}' BorderBrush='{StaticResource Rim}' BorderThickness='1' Padding='6'>
                <Border.Effect><DropShadowEffect BlurRadius='22' ShadowDepth='6' Direction='270' Opacity='0.55'/></Border.Effect>
                <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>
              </Border>
            </Popup>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='bd' Property='Background' Value='#30FFFFFF'/></Trigger>
            <Trigger Property='IsSubmenuOpen' Value='True'><Setter TargetName='bd' Property='Background' Value='#30FFFFFF'/></Trigger>
            <Trigger Property='HasItems' Value='True'><Setter TargetName='arrow' Property='Visibility' Value='Visible'/></Trigger>
            <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType='{x:Type ToolTip}'>
    <Setter Property='Background' Value='#F01C1C24'/>
    <Setter Property='Foreground' Value='{StaticResource Text}'/>
    <Setter Property='BorderBrush' Value='#40FFFFFF'/>
    <Setter Property='Padding' Value='10,6'/>
  </Style>

  <!-- ComboBox -->
  <Style TargetType='{x:Type ComboBox}'>
    <Setter Property='Foreground' Value='{StaticResource Text}'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='FocusVisualStyle' Value='{StaticResource FocusBox}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='{x:Type ComboBox}'>
          <Grid>
            <ToggleButton Focusable='False' ClickMode='Press' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>
              <ToggleButton.Template>
                <ControlTemplate TargetType='{x:Type ToggleButton}'>
                  <Border x:Name='b' Background='{StaticResource Inset}' BorderBrush='#30FFFFFF' BorderThickness='1' CornerRadius='11'>
                    <TextBlock Text='▾' HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,12,0' Foreground='{StaticResource Muted}'/>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{StaticResource Accent}'/></Trigger>
                    <Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{StaticResource Accent}'/></Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </ToggleButton.Template>
            </ToggleButton>
            <ContentPresenter IsHitTestVisible='False' Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}' Margin='12,7,32,7' VerticalAlignment='Center' HorizontalAlignment='Left'/>
            <Popup IsOpen='{TemplateBinding IsDropDownOpen}' Placement='Bottom' VerticalOffset='4' AllowsTransparency='True' Focusable='False' PopupAnimation='Fade'>
              <Border Background='{StaticResource MenuBg}' BorderBrush='#40FFFFFF' BorderThickness='1' CornerRadius='10' Padding='4' Margin='0,0,10,10'
                      MinWidth='{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}' MaxHeight='{TemplateBinding MaxDropDownHeight}'>
                <Border.Effect><DropShadowEffect BlurRadius='16' ShadowDepth='3' Opacity='0.5' Color='#000000'/></Border.Effect>
                <ScrollViewer VerticalScrollBarVisibility='Auto'><ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/></ScrollViewer>
              </Border>
            </Popup>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType='{x:Type ComboBoxItem}'>
    <Setter Property='Foreground' Value='{StaticResource Text}'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='{x:Type ComboBoxItem}'>
          <Border x:Name='bd' CornerRadius='7' Padding='10,6' Background='Transparent'>
            <ContentPresenter VerticalAlignment='Center'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='bd' Property='Background' Value='#38FF3B3B'/></Trigger>
            <Trigger Property='IsSelected' Value='True'><Setter Property='Foreground' Value='{StaticResource Accent}'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>";

        private static ResourceDictionary _dict;
        public static ResourceDictionary Dict => _dict ?? (_dict = (ResourceDictionary)XamlReader.Parse(Xaml));

        /// <summary>
        /// เปิดเมนูแบบมีธีม — ContextMenu เป็น popup นอก visual tree ของหน้าต่าง จึงไม่ได้ style/ฟอนต์จากหน้าต่าง
        /// และ Placement=MousePoint บนหน้าต่าง AllowsTransparency เด้งไปมุมจอ (0,0) จึงกำหนดตำแหน่งเทียบกับ target เอง
        /// </summary>
        public static void ShowMenu(ContextMenu m, UIElement target, bool alignRightBelow)
        {
            m.Resources.MergedDictionaries.Add(Dict);
            m.FontFamily = Font;
            TextOptions.SetTextFormattingMode(m, TextFormattingMode.Ideal);
            m.PlacementTarget = target;
            if (alignRightBelow)
            {
                // ชิดขวาใต้ปุ่ม (ปุ่มอยู่มุมขวาบน)
                m.Placement = System.Windows.Controls.Primitives.PlacementMode.Custom;
                m.CustomPopupPlacementCallback = (popup, tgt, off) => new[]
                {
                    new System.Windows.Controls.Primitives.CustomPopupPlacement(new Point(tgt.Width - popup.Width + 10, tgt.Height + 6), System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal),
                    new System.Windows.Controls.Primitives.CustomPopupPlacement(new Point(tgt.Width - popup.Width + 10, -popup.Height - 6), System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal),
                };
            }
            else
            {
                var p = System.Windows.Input.Mouse.GetPosition(target);
                m.Placement = System.Windows.Controls.Primitives.PlacementMode.Relative;
                m.HorizontalOffset = p.X; m.VerticalOffset = p.Y;
            }
            m.IsOpen = true;
        }

        public static void Apply(FrameworkElement w)
        {
            w.Resources.MergedDictionaries.Add(Dict);
            if (w is Window win)
            {
                win.FontFamily = Font; win.Foreground = Text;
                TextOptions.SetTextFormattingMode(win, TextFormattingMode.Ideal);
                TextOptions.SetTextRenderingMode(win, TextRenderingMode.Grayscale);   // บนพื้นโปร่งแสง ClearType ให้ขอบสีเพี้ยน
            }
        }
    }
}
