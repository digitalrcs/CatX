param([string]$Output="$PSScriptRoot\..\tmp\petting-review")
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
Add-Type -Path "$PSScriptRoot\..\src\CatX\bin\Release\net8.0-windows\win-x64\CatX.dll"
[IO.Directory]::CreateDirectory([IO.Path]::GetFullPath($Output)) | Out-Null
$app=[CatX.App]::new(); $app.InitializeComponent(); $app.ShutdownMode='OnExplicitShutdown'
$flags=[Reflection.BindingFlags]'Instance,NonPublic'
$area=[System.Windows.Rect]::new(0,0,1280,800)
try {
    foreach($style in @('Calico','Realistic Tabby')) {
        $settings=[CatX.Models.AppSettings]::new(); $settings.CatStyle=$style
        $window=[CatX.CatOverlayWindow]::new($settings)
        try {
            $window.Show(); $window.UpdateLayout()
            $window.GetType().GetField('_animationTimer',$flags).GetValue($window).Stop()
            $cat=$window.GetType().GetField('_behavior',$flags).GetValue($window)
            $hit=$window.GetType().GetMethod('IsCatPixel',$flags)
            $render=$window.GetType().GetMethod('RenderPose',$flags)
            $render.Invoke($window,@([double]0.05)) | Out-Null
            if($hit.Invoke($window,@([System.Windows.Point]::new(0,0)))) { throw 'Transparent corner intercepts clicks' }
            $cat.BeginPetting()
            for($i=0;$i -lt 60;$i++) {
                $cat.Step(.05,$area,[System.Windows.Point]::new(0,0),$null,$null)
                $render.Invoke($window,@([double]0.05)) | Out-Null
            }
            if($cat.Mood.ToString() -ne 'Petting') { throw 'Cat did not lie down' }
            $window.UpdateLayout()
            foreach($facing in @(1,-1)) {
                $window.FindName('DirectionTransform').ScaleX=$facing
                $window.UpdateLayout()
                $bellyPixels=0
                for($x=80;$x -le 185;$x+=5) { for($y=105;$y -le 200;$y+=5) {
                    if($hit.Invoke($window,@([System.Windows.Point]::new($x,$y)))) { $bellyPixels++ }
                } }
                if($bellyPixels -lt 10) { throw "$style has no reachable belly when facing $facing" }
            }
            $hook=$window.GetType().GetMethod('PetWindowMessage',$flags)
            $screenPoint=$window.PointToScreen([System.Windows.Point]::new(0,0))
            $packed=(([long][int]$screenPoint.Y -band 65535) -shl 16) -bor ([long][int]$screenPoint.X -band 65535)
            $hookArgs=[object[]]@([IntPtr]::Zero,[int]0x84,[IntPtr]::Zero,[IntPtr]::new($packed),$false)
            $result=$hook.Invoke($window,$hookArgs)
            if($result.ToInt64() -ne -1 -or !$hookArgs[4]) { throw 'Clear-pixel native hit test did not pass through' }
            $activateArgs=[object[]]@([IntPtr]::Zero,[int]0x21,[IntPtr]::Zero,[IntPtr]::Zero,$false)
            if($hook.Invoke($window,$activateArgs).ToInt64() -ne 3) { throw 'Petting can activate the overlay' }
            $cat.RubBelly(12)
            if(!$cat.Purring) { throw 'Rubbing did not purr' }
            $window.FindName('DirectionTransform').ScaleX=$cat.Facing
            $render.Invoke($window,@([double]0.05)) | Out-Null
            if($style.StartsWith('Realistic') -and $window.GetType().GetField('_clipTime',$flags).GetValue($window) -lt 2.5) { throw 'Lying frames did not advance' }
            $window.UpdateLayout()
            $visual=[System.Windows.Media.DrawingVisual]::new(); $drawing=$visual.RenderOpen()
            $rect=[System.Windows.Rect]::new(0,0,256,224)
            $drawing.DrawRectangle([System.Windows.Media.Brushes]::Cornsilk,$null,$rect)
            $brush=[System.Windows.Media.VisualBrush]::new($window.Content)
            $brush.ViewboxUnits='Absolute'; $brush.Viewbox=$rect
            $drawing.DrawRectangle($brush,$null,$rect); $drawing.Close()
            $bitmap=[System.Windows.Media.Imaging.RenderTargetBitmap]::new(256,224,96,96,[System.Windows.Media.PixelFormats]::Pbgra32)
            $bitmap.Render($visual)
            $encoder=[System.Windows.Media.Imaging.PngBitmapEncoder]::new()
            $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
            $stream=[IO.File]::Create((Join-Path $Output "$style.png"))
            try { $encoder.Save($stream) } finally { $stream.Dispose() }
            "PASS: $style lying pose, mirrored belly hit testing, clear-pixel passthrough, and purr response."
        } finally { $window.Close() }
    }
} finally { $app.Shutdown() }
