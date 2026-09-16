param([string]$Output="$PSScriptRoot\..\tmp\main-window-review")
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
Add-Type -Path "$PSScriptRoot\..\src\CatX\bin\Release\net8.0-windows\win-x64\CatX.dll"
[IO.Directory]::CreateDirectory([IO.Path]::GetFullPath($Output)) | Out-Null
$app=[CatX.App]::new(); $app.InitializeComponent(); $app.ShutdownMode='OnExplicitShutdown'
$flags=[Reflection.BindingFlags]'Instance,NonPublic'
$window=[CatX.MainWindow]::new()
try {
    $window.GetType().GetField('_reviewOnly',$flags).SetValue($window,$true)
    $window.GetType().GetField('_autoLockTimer',$flags).GetValue($window).Stop()
    $window.Show(); $window.UpdateLayout()
    $timer=$window.GetType().GetField('_heroTimer',$flags).GetValue($window)
    if(!$timer.IsEnabled) { throw 'Main cat animation did not start' }
    $window.Hide()
    if($timer.IsEnabled) { throw 'Hidden window wastes animation ticks' }
    $window.Show(); $window.UpdateLayout()
    if(!$timer.IsEnabled) { throw 'Animation did not resume' }
    foreach($height in @(700,620)) {
        $window.Height=$height; $window.UpdateLayout()
        $safety=$window.FindName('SafetyMessage')
        $origin=$safety.TranslatePoint([System.Windows.Point]::new(0,0),$window.Content)
        if($origin.Y -lt 0 -or ($origin.Y+$safety.ActualHeight) -gt $window.Content.ActualHeight) { throw "Safety message clipped at height $height" }
    }
    $window.Height=700; $window.UpdateLayout()
    if($window.FindName('SettingsScroll').ScrollableHeight -gt 1) { throw 'Default window still needs scrolling' }
    $animate=$window.GetType().GetMethod('AnimateHero',$flags)
    foreach($state in @(@('standing',0),@('wink',2.7),@('sitting',8),@('lying',16))) {
        $animate.Invoke($window,@([double]$state[1])) | Out-Null
        $window.UpdateLayout()
        if($state[0] -eq 'wink' -and $window.FindName('HeroLeftEye').ScaleY -ge $window.FindName('HeroRightEye').ScaleY) { throw 'Wink did not close one eye' }
        $root=$window.Content
        $rect=[System.Windows.Rect]::new(0,0,$root.ActualWidth,$root.ActualHeight)
        $visual=[System.Windows.Media.DrawingVisual]::new(); $draw=$visual.RenderOpen()
        $draw.DrawRectangle($window.Background,$null,$rect)
        $brush=[System.Windows.Media.VisualBrush]::new($root); $brush.ViewboxUnits='Absolute'; $brush.Viewbox=$rect
        $draw.DrawRectangle($brush,$null,$rect); $draw.Close()
        $bitmap=[System.Windows.Media.Imaging.RenderTargetBitmap]::new([int]$rect.Width,[int]$rect.Height,96,96,[System.Windows.Media.PixelFormats]::Pbgra32)
        $bitmap.Render($visual)
        $encoder=[System.Windows.Media.Imaging.PngBitmapEncoder]::new(); $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
        $stream=[IO.File]::Create((Join-Path $Output ($state[0]+'.png')))
        try { $encoder.Save($stream) } finally { $stream.Dispose() }
    }
    'PASS: safety footer visible at default/minimum height; settings fit without scrolling; mascot winks, sits, lies down; animation pauses when hidden.'
} finally { $window.Close(); $app.Shutdown() }
