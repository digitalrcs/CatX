# CatX 1.4.0

More natural cat behavior, petting with purrs, and mouse gifts that reach their destination.

- One randomly chosen eligible cat hunts the shared mouse at a time.
- A captured mouse can be given to another cat, who eats it with a non-graphic animation.
- Gift deliveries take priority over roaming, naps, and cursor play. Removed the 10-second delivery deadline; recovery now detects a genuine lack of progress.
- Replaced the movement-interval selector with natural random pauses between activities.
- Click a cat to have it lie down. Hold the left mouse button and stroke its body to hear a quiet purr. It gets up after eight seconds without petting. No rollover.
- A taller main window keeps the safety reminder visible. Its illustration winks, swishes its tail, sits, and lies down in place.
- Added 280 realistic eating frames across seven coats; petting reuses the existing lying-down animation.

## Install or update

Close older CatX instances. Download **CatX-Setup-1.4.0.exe**, or extract **CatX-Windows11-1.4.0.zip** and run **Setup.exe**. For portable use, extract **CatX-win-x64.zip** and run **CatX.exe**.

Windows 11 x64. No separate .NET or Blender installation required. This community release remains unsigned. Checksums are in **SHA256SUMS.txt**; realistic-cat assets retain their original third-party licensing.

Validation: 39 automated tests, including a long-distance gift delivery across a 3840-pixel desktop; WPF petting, main-window layout, animation, and scene reviews; all 2275 realistic frames validated.
