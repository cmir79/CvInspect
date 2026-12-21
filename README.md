# CvInspect

[![ci](https://github.com/cmir79/CvInspect/actions/workflows/ci.yml/badge.svg)](https://github.com/cmir79/CvInspect/actions/workflows/ci.yml) [![License: Apache-2.0](https://img.shields.io/badge/license-Apache--2.0-blue.svg)](https://github.com/cmir79/CvInspect/blob/main/LICENSE)

[![NuGet CvInspect](https://img.shields.io/nuget/v/CvInspect?logo=nuget&label=CvInspect)](https://www.nuget.org/packages/CvInspect)
[![NuGet CvInspect.Imaging](https://img.shields.io/nuget/v/CvInspect.Imaging?logo=nuget&label=CvInspect.Imaging)](https://www.nuget.org/packages/CvInspect.Imaging)
[![NuGet CvInspect.Imaging.Gev](https://img.shields.io/nuget/v/CvInspect.Imaging.Gev?logo=nuget&label=CvInspect.Imaging.Gev)](https://www.nuget.org/packages/CvInspect.Imaging.Gev)
[![NuGet CvInspect.Wpf](https://img.shields.io/nuget/v/CvInspect.Wpf?logo=nuget&label=CvInspect.Wpf)](https://www.nuget.org/packages/CvInspect.Wpf)
[![NuGet CvInspect.Avalonia](https://img.shields.io/nuget/v/CvInspect.Avalonia?logo=nuget&label=CvInspect.Avalonia)](https://www.nuget.org/packages/CvInspect.Avalonia)

Machine-vision inspection toolkit for .NET, based on [OpenCvSharp](https://github.com/shimat/opencvsharp).

All algorithms operate on plain `OpenCvSharp.Mat` images and are pure and deterministic —
the same input always produces the same result, so tools can be replayed and verified offline.

**See it before installing anything:** every release ships a self-contained
[`CvInspect.Demo.exe`](https://github.com/cmir79/CvInspect/releases/latest) (Windows x64, no .NET
install needed) — a synthetic part that moves while a pattern fixture drags the line, circle and blob
tools along with it; build the tool chain, drag the shapes, save the recipe. Details in the
[demo README](https://github.com/cmir79/CvInspect/blob/main/samples/CvInspect.Demo/README.md).

## Why CvInspect

This is the algorithm layer of a production inspection stack, extracted and published as-is —
releases up to 0.36 (OpenCvSharp4) run on factory lines today; the OpenCvSharp5 line starts with 0.37.
What it does differently from "OpenCV plus a display":

- **A pattern finder built around measurements, not defaults.** Rotation (and optional scale) is a
  coarse-to-fine stepped search with parabolic angle interpolation and a parallel angle sweep.
  Rectangular templates rotate the *scene* rather than the template, because masked matching
  measured 6× slower (with OpenCV 4.x); circular templates keep the mask since it does real work there. A search
  region is the *allowed centre region*, so a target half outside the box is still found. Empty
  scenes finish at the coarse stage and return early (measured 3.7 s → 0.05 s with OpenCV 4.x) — *early*, not empty:
  a rectangle-trained template still returns its best candidate carrying a near-zero score, so
  **judge on the score against `AcceptScore`, never on "a pose came back" or on the result count**.
  Multiple hits come
  out non-overlapping with a suppression radius. The minimum reliable coarse size (`11 px`
  geometric-mean side) was derived from 80-trial-per-cell synthetic sweeps across aspect ratios
  (with OpenCV 4.x; not re-run on 5.1), and the finder *reports* it rather than silently overriding your settings.
- **A fixture without a coordinate-space tree.** The pattern finder returns a `CvPose` — one
  similarity transform (rotation, isotropic scale, translation about the taught origin) — and
  `CvInspGeom.XformByPose` moves every taught tool geometry (caliper segments, circle centres,
  search regions) onto the found part, so downstream tools follow it. The transform is explicit and
  algebraic (`Inverse`, `Compose`) rather than an implicit space tree: replays stay deterministic and
  nothing hides in a hierarchy, at the price that stacking fixtures is the caller's job.
- **Caliper metrology.** Edges come from 1-D projected profiles with parabolic sub-pixel
  refinement; line and circle finders are caliper arrays with two-pass refit, outlier drop and
  RMS/angle gates, and every fit carries its residual so you can gate on quality, not just on found/not found.
- **Pure and deterministic.** Tools are static functions over `Mat`: same input, same output.
  Recipes can be replayed offline and the test suite pins real defects that were observed.
- **Teaching UI without boilerplate.** Option POCOs carry attributes and supply their own teaching
  shapes (`ICvShapeSource`, in the core); from those alone the WPF and Avalonia packages build the
  property editor, draw the draggable search shapes and show the localized labels, and
  `System.Text.Json` persists them with string enums.
- **Acquisition without vendor SDKs.** `CamFrame` is a GC-owned buffer with no lifetime contract,
  GigE cameras are driven by a managed protocol implementation (no drivers, no vendor DLLs), and
  virtual/video sources make offline work identical to live work.
- **Small surface.** The core depends on the managed `OpenCvSharp5` assembly only, targets
  `net8.0`, and never uses reflection-based serialization.

## Tools

- **Caliper** (`CvCaliper`) — projected edge detection along a search axis with polarity / contrast / selection rules
- **Line finder** (`CvLineFinder`) — caliper array + robust line fit (outlier drop, refit, RMS gate)
- **Circle finder** (`CvCircleFinder`) — radial caliper array + circle fit, with convergent two-pass refit
- **Hough circle finder** (`CvHoughCircleFinder`) — classic Hough transform search
- **Pattern matcher** (`CvPatternFinder` / `CvPatternTeach`) — rotation/scale-stepped template matching with coarse-to-fine search (rectangular templates rotate the scene; circular templates use a mask)
- **Blob finder** (`CvBlobFinder`) — thresholded connected components with geometric filters
- **Color segmentation** (`CvColorSegment`) — HSV band segmentation with trainable band
- **Crop and preprocess** (`CvImageOps.Crop` with `CvCropOpt`, `CvImageOps.Preprocess` with `CvImageProcessOpt`) —
  two separate stages: the crop moves the origin, the preprocess resamples and denoises, and
  `CvImageOps.MapOf(used, pre)` maps results back to the original through both
- **Region / ring masks, ring fill, unwrap geometry, pose & space mapping, geometry fitting**
  (`CvRegionMask`, `CvRingFill`, `CvUnwrapGeom`, `CvPose`, `CvSpaceMap`, `CvFit`, `CvInspGeom`, `CvLineGeom`)
- **Overlay primitives** (`ViOverlay`, `ViDraw`, `ViHud`) — renderer-neutral result graphics
  (segments, labels, rects, polylines) that any display layer can draw. `ViOverlay.CropTo` gives a copy
  for showing a result on the cropped region, with the summary HUD (`ViOverlayLabel.IsHud`; its verdict, title
  and lines as data in `ViOverlayLabel.Hud`) put back in its corner
  (on `CvDispCtrl`, turn on `ClipOverlayToImage` for that view). Items are init-only; each type has a
  copy constructor, so a changed copy names only what changes —
  `new ViOverlayLabel(label) { FontSize = label.FontSize * 1.5f }` — and keeps up when a property is added.
  `ViOverlayRect.FillOpacity` and `ViOverlayPoly.FillOpacity` (0 by default = no fill; since 0.36) add a
  translucent fill in the item's `Color`, e.g. one rect per cell of a heat map. The display controls, their
  save-with-graphics and `RenderWithOverlay` all draw it by this rule — follow it to get the same picture
  from your own renderer:
  - NaN and negative values mean 0, values above 1 mean 1; alpha = `Math.Round(v * 255, MidpointRounding.AwayFromZero)`.
    An alpha of 0 draws no fill (the picture is the same as without the property). The painted alpha is that
    alpha multiplied by the colour's own: `(Color.A * alpha + 127) / 255` in integers (an opaque colour keeps it as is).
  - The fill is drawn first, then the outline, which is exactly as without a fill (same colour, width and dash).
  - The fill area is the outline's centre path: the four corners of the rect with its rotation applied, or the
    polygon's points closed back to the first. It is neither grown nor shrunk by the line width.
    A self-intersecting polygon is filled even-odd (GDI+ `FillPolygon`'s default `Alternate`).
  - Only closed polygons fill: an open polyline (`IsClosed = false`) or one with fewer than 3 points ignores the value.
  - Fills are blended source-over in list order, so overlapping fills get darker where they overlap.
  - There is no fill-only mode; the outline is always drawn. `CropTo` and the copy constructors carry the value.

  Overlay and edit-shape colours are `ViColor` values (ARGB, since 0.37). Renderers draw A, R, G, B as given;
  there is no name-to-colour table on the display side.
  - Seven static colours keep the names of the former enum — `Green`, `Red`, `Cyan`, `Orange`, `Yellow`, `White`,
    `Teal` — with the standard named-colour values the display controls drew for them before, so existing pictures do not change.
  - `FromRgb`, `FromArgb` and `WithAlpha` (e.g. `ViColor.Red.WithAlpha(128)` for a translucent line or label).
  - `ViColor.Parse`, `TryParse` and `ParseOr` read the 141 standard colour names shared by WPF, Avalonia and
    System.Drawing (case-insensitive), `#RRGGBB` and `#AARRGGBB`. `ToString` writes `#AARRGGBB`; System.Text.Json,
    Json.NET and the `TypeConverter` read and write that string. Use `ParseOr` where an overlay is built during an
    inspection run, so a bad colour string cannot throw there.

  Migrating from `ViOverlayColor`:
  - Rename the type: `ViOverlayColor.Red` becomes `ViColor.Red`, `ViOverlayColor?` becomes `ViColor?`.
  - The seven colours are static properties, not constants, so a plain rename does not compile where a constant
    is required: a `case` label or switch pattern on the colour, a default parameter value, an attribute argument.
    Compare with `==`, take a `ViColor?` that defaults to `null`, or read `A`, `R`, `G`, `B` directly.
    Enum-only code (`Enum.GetValues`, casts to `int`) has no counterpart.
  - `default(ViColor)` is transparent (the enum's default was `Green`). Overlay items still default to `Green`
    and edit shapes to `Yellow`, but your own fields that hold a colour need an explicit initial value.
  - Eight-digit hex is alpha first, `#AARRGGBB` (the WPF, Avalonia and GDI order), the reverse of CSS `#RRGGBBAA`.
  - Colour names stored as strings by a string enum converter still read, since the seven names are standard names.
    Colours stored as numbers — the enum written by System.Text.Json without a string enum converter,
    `0` = `Green` … `6` = `Teal` — no longer read: the JSON converter throws `JsonException` on any token that is
    not a string. Rewrite saved files to names or `#AARRGGBB` before upgrading.

Companion packages keep this core platform-neutral: **CvInspect.Wpf** (WPF display control,
shape dragging, property editor), **CvInspect.Avalonia** (the same display control and property
editor for [Avalonia](https://avaloniaui.net/), for Windows and Linux — first released in 0.34; see
[Limits](#limits) for how far it has been checked), **CvInspect.Imaging** (camera acquisition
contract with virtual / VideoCapture sources, and a factory that vendor adapters register into) and
**CvInspect.Imaging.Gev** (GigE Vision cameras spoken to directly — no vendor SDK, no
proprietary DLLs). The five packages share one version number; upgrade them as a set.

## Install

```
dotnet add package CvInspect
```

The package depends only on the managed `OpenCvSharp5` assembly (5.1.0.20261220).
**Pick a native runtime yourself, at the same version** — for example one of:

```
dotnet add package OpenCvSharp5.runtime.win --version 5.1.0.20261220
dotnet add package OpenCvSharp5.official.runtime.linux-x64 --version 5.1.0.20261220
```

**The managed binding and the native runtime must be the same release.** A mismatched pair can
answer a version query normally and then fail on the next call — an exception, or an access
violation that ends the process (a design assumption; a mismatched pair was not reproduced here).
Check the pair once at startup, before any other OpenCV call:

```csharp
var cv = CvNative.Probe();   // calls Cv2.GetVersionString() once; never throws
if (!cv.IsPaired)
{
    // e.g. log and refuse to start the inspection: do not call OpenCV any further.
    Console.Error.WriteLine(
        $"OpenCV mismatch: binding {cv.ManagedVersion} expects {cv.ExpectedOpenCv}, " +
        $"native answered {cv.NativeOpenCv ?? "nothing"} from {cv.LoadedPath ?? "?"} ({cv.Error?.GetType().Name})");
}
```

`Probe` compares the first three version numbers only, so it cannot tell two OpenCvSharp builds of
the same OpenCV release apart; ship the native file together with the managed DLL (or compare file
hashes) if that matters. What to do on a mismatch is the application's decision.

The Windows `OpenCvSharp5.Windows` meta-package also works, but besides the runtime it pulls in
`OpenCvSharp5.GdipExtensions` (and `OpenCvSharp5.WpfExtensions` for `net8.0-windows` projects).
Either way, the Windows native runtime ships an `opencv_videoio_ffmpeg` codec
(`opencv_videoio_ffmpeg510_64.dll`) that is LGPL-2.1 — the meta-package pulls in
`OpenCvSharp5.runtime.win`, so picking the runtime package directly carries the same codec.
On Linux there is no separate codec file to drop: the runtime packages' README (`README.runtime.md`
of 5.1.0.20261220, as shipped inside `OpenCvSharp5.runtime.win`) states that the full
`OpenCvSharp5.official.runtime.linux-x64` package links FFmpeg (LGPL-2.1) and Tesseract statically
into `libOpenCvSharpExtern.so`, and points to the `.slim` package (no `videoio`) for a reduced module
set. The same README says the full Linux package needs GTK3 for `highgui` (`libgtk-3-0` on
Ubuntu/Debian, `gtk3` on RHEL/AlmaLinux), which minimal containers may lack, and offers
`OpenCvSharp5.official.runtime.linux-x64.headless` — the full module set without `highgui`, so no
GTK3/X11 dependency. This repository's CI uses the full package on an `ubuntu-latest` runner; the headless
package and a minimal container have not been tried here. The recipe below only covers Windows.
Choosing the runtime is deliberately left to you; see
[THIRD-PARTY-NOTICES.md](https://github.com/cmir79/CvInspect/blob/main/THIRD-PARTY-NOTICES.md).

**Upgrading from 0.36 or earlier (OpenCvSharp4).** Replace every OpenCvSharp4 package your app
references with its OpenCvSharp5 counterpart at the same version as above — the native runtime
(`OpenCvSharp4.runtime.win` → `OpenCvSharp5.runtime.win`, `OpenCvSharp4.official.runtime.linux-x64` →
`OpenCvSharp5.official.runtime.linux-x64`) and any direct `OpenCvSharp4`, `OpenCvSharp4.Windows` or
extensions package too: both bindings ship an assembly named `OpenCvSharp.dll`, so a leftover 4.x
reference collides with the one this package brings (inferred from the file names; not built here).
Target `net8.0` or later — `netstandard2.1` (Unity, Mono) is no longer built, because the binding ships
`net8.0` assets only. **If you need OpenCvSharp4 or `netstandard2.1`, stay on 0.36.x**, which receives
critical fixes only. Overlay colours changed type in the same release — see *Migrating from
`ViOverlayColor`* under [Tools](#tools).
`Mat.FromPixelData` is obsolete in the binding (warning OCVS005): use `Mat.WrapPixelData` to share
the array without copying, or `Mat.CopyFromPixelData` for an independent copy. `CamFrame.AsMat()`
now throws `ArgumentException` (parameter `frame`) when `Stride` is narrower than a row or
`Pixels` is shorter than `Height × Stride` — it never falls back to a copy, because a copy would
silently stop writes through the `Mat` from reaching the frame. `AsMat()` on a frame whose
`CamPixelFormat` is outside the defined three now throws `NotSupportedException` instead of wrapping it
as four channels.
`GevFrameConv` still accepts a buffer whose last row lacks its padding, but now copies it once into a
full `Height × Stride` array (and owns that copy) so the frame can be wrapped; full buffers are owned as
before, without a copy. `WarpAffine` (linear and nearest) and `WarpPolar` outputs are not
byte-identical between the two OpenCV releases (checked on one Windows x64 machine; the test suite's
drift canary pins the 5.1 bytes; the size of the difference is not characterized here) — re-check
tolerances that were tuned against exact values.
Two binding changes surface in consumer code rather than in this library: the `Mat.CvtColor(...)`
extension method is gone (call `Cv2.CvtColor`; this one fails at compile time), and `Mat.At<T>` now
throws when `T` does not match the element type (seen on 5.1.0.20261220 with `At<byte>` on `CV_8UC3`
and `CV_16UC1`) — OpenCvSharp4 read the first bytes silently. The second one passes the
build and fails on the first frame, so search for `At<` on multi-channel or 16-bit `Mat`s and read them
with a matching `T` or through `Ptr`.

**If you do not want that codec in your output**, drop it during the build. Only
`CvInspect.Imaging`'s `VideoCaptureCam` (video-file playback) needs it, and `videoio` is
demand-loaded, so everything else keeps working without it — USB webcams included, since they go
through the Media Foundation / DirectShow backends inside the main native library (the demo's
single-file exe shipped without the codec and streamed a webcam — checked with the OpenCvSharp4
runtime, not re-run on 5.1). Two targets are required, because
the publish list and the build output are separate item flows — removing from one leaves the
file in the other:

```xml
<!-- Directory.Build.targets, at your solution root -->
<Project>
  <!-- Publish list. A single-file bundle is fixed at ComputeResolvedFilesToPublishList, so the
       removal has to run after that target: removing after ComputeFilesToPublish only stops the
       loose copy and leaves the codec inside the bundled exe. -->
  <Target Name="DropVideoCodecFromPublish" AfterTargets="ComputeResolvedFilesToPublishList">
    <ItemGroup>
      <ResolvedFileToPublish Remove="@(ResolvedFileToPublish)"
                             Condition="$([System.String]::Copy('%(ResolvedFileToPublish.Filename)').StartsWith('opencv_videoio_ffmpeg'))" />
    </ItemGroup>
  </Target>
  <!-- Build output (bin\). -->
  <Target Name="DropVideoCodecFromBuild" AfterTargets="ResolveLockFileCopyLocalFiles">
    <ItemGroup>
      <ReferenceCopyLocalPaths Remove="@(ReferenceCopyLocalPaths)"
                               Condition="$([System.String]::Copy('%(Filename)').StartsWith('opencv_videoio_ffmpeg'))" />
    </ItemGroup>
  </Target>
</Project>
```

Measured on this repository's own samples with `OpenCvSharp5.runtime.win` 5.1.0.20261220: the
codec file is 41 MB of `samples/CvInspect.GevProbe`'s 129 MB publish output, and the demos' `bin\`
(which carry these two targets) holds `OpenCvSharpExtern.dll` without it. With the earlier
OpenCvSharp4 runtime the demo's self-contained single-file exe extracted only
`OpenCvSharpExtern.dll` (verified with `DOTNET_BUNDLE_EXTRACT_BASE_DIR`; not re-run on 5.1). The
bundled `deps.json` still names the codec as a package asset, so a byte search of the exe finds the
file name — that is the manifest, not the file.

## Targets

`net8.0` (consumable from any later .NET). Up to 0.36 the platform-neutral packages also built
`netstandard2.1` for Unity and Mono; the OpenCvSharp5 binding ships `net8.0` assets only, so that
target is gone. The library itself never uses reflection-based JSON serialization (translation
files are read with `JsonDocument`).

| Package | Targets |
|---|---|
| `CvInspect`, `CvInspect.Imaging`, `CvInspect.Imaging.Gev` | `net8.0` |
| `CvInspect.Wpf` | `net8.0-windows` |
| `CvInspect.Avalonia` | `net8.0`, Avalonia 12.1.4 or later |

**With CvInspect.Avalonia, keep every `Avalonia.*` package on the same version.** Referencing a lower
`Avalonia` directly stops the restore (NU1605), but a lower `Avalonia.Desktop` mixes versions
without any warning.

## Localization

Property metadata (`[CvCategory]`, `[CvName]`, `[CvDesc]`) derives from the standard
`System.ComponentModel` attributes, so any property grid renders localized names without
knowing this library. Resolution order:

1. `CvLoc.Resolver` — inject your own translator (`Func<string, string?>`, return `null` for unknown keys)
2. Built-in tables — the embedded `cv.{culture}.json` is loaded first, and a loose
   `Assets/lang/cv.{culture}.json` next to the executable overrides it per key;
   `CvLoc.Culture` selects the language (`"en"` default, `"ko"` included; regional tags
   such as `ko-KR` fold to their parent language). The package ships the tables embedded
   only — for field edits, create the loose file yourself with just the keys you want to
   change (partial files merge over the embedded table). **Set `CvLoc.Culture` at startup even
   when you want English** — the default cannot tell "never chosen" from "chose `en`";
   `CvLoc.IsCultureSet` reports which, and the first lookup without it (and without a `Resolver`)
   raises one `System.Diagnostics.Trace` warning
3. The raw key, with a one-time `CvLoc.MissingKey` notification

Category display order is exposed as `CvCategoryAttribute.Order` (see `ICvOrderedCategory`);
unnumbered categories sort last. The category string itself carries no ordering prefix.

Note: `CategoryAttribute.Category` caches its translated string per attribute instance on
first read (a BCL limitation), and `TypeDescriptor`-based grids reuse those instances for
the process lifetime. A grid that must follow a live language switch should re-translate
via `CvCategoryAttribute.ScopedKey` + `CvLoc.T` rather than the cached `Category` string.

## Pixel source contract

`ICvPixelSource` is the core's small interop contract for 8-bit pixel buffers (`Pixels`, `Width`,
`Height`, `Stride`, `Channels`). The core itself never consumes it; it exists so sibling packages
can meet without referencing each other — `CvInspect.Imaging`'s `CamFrame` implements it and
`CvDispCtrl` (in both `CvInspect.Wpf` and `CvInspect.Avalonia`) accepts it, holding the array by
reference instead of copying.
Implementations must treat `Pixels` as immutable once published. Rows are top-down and interleaved;
`Stride` is at least `Width × Channels`, `Pixels` holds at least `Height × Stride` bytes (the last row's
padding included), and `Channels` is 1, 3 or 4 — `CamFrame.AsMat()` throws `ArgumentException` on a
buffer that breaks the first two.

## Logging

**Attach a sink at startup, as soon as your logger can write, and assert `CvLog.IsAttached` in
your startup checks.** The library never writes logs itself; without a sink its diagnostics go
nowhere. `GevLogBridge` only carries the GigE layer into `CvLog` — it does not give you a sink, so a
host with the bridge in place and no sink looks wired and is not. One consumer ran a line for two
days that way, and every control-loss reason, dropped-frame line and ignored-call warning was lost.
That state is now visible: the last 64 lines are held and replayed when a sink attaches (behind one
line saying so), anything older is counted in `CvLog.DroppedCount`, and the first held line raises
one `System.Diagnostics.Trace` warning. Because of the replay, order the startup as *logger ready →
`CvLog.Sink` → cameras*: attaching after the logger is up loses nothing, while a sink attached
before the logger can write hands the replay to a logger that is not listening yet — those lines go
to a logger that discards them, and nothing counts them. **A sink that throws never takes the caller
with it** — neither the attach (a plain property assignment) nor a publish, which runs on acquisition
threads and teardown paths where an already-disposed logger is a common way to throw. The undelivered
line goes to the diagnostic trace instead, and lines a throwing sink did not receive during replay are
put back and replay when a sink is attached again. The attach itself is one line:

```csharp
CvLog.Sink = (level, source, message, ex) => myLogger.Log(level, source, message, ex);
```

## Threads

`CvParallel.MaxThreads` is the one parallelism cap for the tools, process-wide.

- **0 (the default) means unset, which is the behaviour before the setting existed:** the line and circle
  finders run their calipers one after another, and the pattern finder's angle and scale sweeps use
  `Parallel.For` with no cap.
- **1 or more caps both.** A line or circle finder pass splits its calipers across up to that many threads,
  but only when the pass is large enough — calipers × profile length (2·max(2, ⌊search length / 2⌋) + 1) ×
  projection width (at least 1) of at least 20,000 samples. Below that the pass stays serial, because waking pool
  threads can cost more than a small pass saves when it runs once per inspection. The default caliper size
  (search 40, projection 5) stays serial even with 90 calipers. The pattern finder uses the value as
  `MaxDegreeOfParallelism` for every sweep, so 1 makes it serial as well.
- **Results do not depend on the thread count, down to the bit.** Caliper hits are written to their caliper's
  slot and collected in caliper order (the fit depends on point order), and refit passes run one after
  another. If calipers throw, the exception of the lowest-numbered one is rethrown in its own type, as the
  serial loop would have thrown it — it is not wrapped in an `AggregateException`.
- **If your application already runs several finder calls in parallel, set it to 1** — nested
  parallelism oversubscribes the thread pool. 0 keeps the calipers serial but leaves the pattern finder's
  sweeps uncapped, as before the setting existed.
- The value is read once per loop (caliper pass or pattern sweep); changing it while a loop runs affects the
  next loop. It is not part of any option class or recipe, and the library reads no environment variable —
  set it at startup from your own configuration. Negative values throw `ArgumentOutOfRangeException`.

Caliper samples are read through a pointer into the `Mat`, one byte per pixel — the first byte of each
element, with no type check. Pass a single-channel 8-bit `Mat`: on a BGR image the calipers (and the line
and circle finders built on them) sample the blue channel only, and on 16-bit data they read the low byte,
with no error. The only range check is an internal bounds test written so that NaN coordinates also fail
it; a coordinate that got past it would read outside the image — returning garbage, or ending the process
with an access violation. A disposed `Mat` that reaches caliper sampling throws `ObjectDisposedException`
(a line segment shorter than 2 px or a circle radius below 3 px returns no result before the image is read).

## Serializing tool options

Tool option POCOs (`Cv*Opt`) are annotated for `System.Text.Json`: delegate-typed hook
properties (train hooks, shape-sync callbacks) and volatile runtime values are marked
`[JsonIgnore]`, and option enums carry `JsonStringEnumConverter` so they serialize as
identifier strings — saved recipes survive enum evolution, and old integer-valued files
still deserialize. If you persist them with another serializer (e.g. Json.NET),
configure it to skip delegate-typed members.

**Recipes saved before 0.27.** Cropping used to live in `CvImageProcessOpt` and moved to its own
`CvCropOpt` (same property names, so an old image-process file read as a `CvCropOpt` gives the crop
back). An old file with the crop on still loads, but `Preprocess` refuses to run until the crop is
moved — the tools after it were taught on the cropped image, and running them uncropped would put
every one of them off by the crop origin with nothing looking wrong. Call `CvCropOpt.FromLegacy`
when the recipe loads, put the returned crop in front, and save the image-process file again so the
crop is not moved a second time. With `System.Text.Json` that save also drops the old keys; a
serializer that ignores its conditional attributes (Json.NET) keeps writing them as `false`/`0`,
which reads back as a crop that is off.

This is a one-way step: once a migrated recipe is saved, a host on 0.26.x or earlier reads no crop
from the image-process file and does not know the crop tool — it runs uncropped, with no error.
Roll recipes back together with the host (keep a copy from before the first 0.27 save).

## Samples

- `samples/CvInspect.Demo` ([README](https://github.com/cmir79/CvInspect/blob/main/samples/CvInspect.Demo/README.md),
  [screenshot](https://github.com/cmir79/CvInspect/blob/main/samples/CvInspect.Demo/screenshot.png),
  [download the exe](https://github.com/cmir79/CvInspect/releases/latest)) — a WPF window that wires
  everything together as a recipe: `VirtualCam` playing a synthetic part that shifts and rotates, or any
  USB webcam on the PC opened by VID/PID through `CamOpt.SerialNumber`, `CvDispCtrl` showing the `CamFrame` directly, an ordered tool chain (crop, preprocess, pattern, line,
  circle, blob) edited through draggable search shapes and the `CvPropEditCtrl` parameter editor, a
  pattern fixture (`CvPose`) that moves the tools below it onto the found part, crop and preprocess stages whose
  results map back through `CvSpaceMap`, and recipe save/load as a plain folder of JSON plus the
  trained template PNG.
- `samples/CvInspect.GevProbe` — a console tool that opens a GigE camera with no vendor SDK and
  dumps what the adapter sees (transport statistics, frame geometry, saved frames).
- `samples/CvInspect.UsbCamProbe` — a console tool for verifying USB webcam identity on a
  multi-camera PC: enumerates devices, snaps one frame per index and backend, then reopens each
  camera by VID/PID through `CamOpt.SerialNumber` so the two pictures can be compared.

- `samples/CvInspect.Demo.Avalonia` — the same window built on CvInspect.Avalonia (same view-model,
  recipe and synthetic part, compiled from the WPF demo's files). From source only:
  `dotnet run --project samples/CvInspect.Demo.Avalonia`; the release exe is the WPF demo. The Avalonia
  test suite opens the window headless and checks that the synthetic part is shown and the recipe
  runs; not yet run on macOS (no OpenCV runtime is referenced there — add one).

The Avalonia controls' usage is in the
[CvInspect.Avalonia README](https://github.com/cmir79/CvInspect/blob/main/src/CvInspect.Avalonia/README.md).

## Tests

```
dotnet test
```

The suite is a regression harness rather than an exhaustive unit-test corpus: each case pins a
defect that was actually observed — Bayer phase parity, packed-format bit depth, buffer length
bounds, reconnect invariants, exposure-grid snapping — so a failure message states why that case
exists. It needs no camera and no network.

One case is different: a drift canary pins the output bytes of a few interpolating operations
(`WarpAffine`, `WarpPolar`) for the referenced OpenCV build. It fails when the native runtime changes —
or when IPP is disabled (`OPENCV_IPP=disabled`) — which is a notice that results moved, not a defect.

`tests/CvInspect.Wpf.Tests` renders `CvDispCtrl` off-screen (no window) and compares pixels: the
`ICvPixelSource` path against the `Mat` path, row padding, and what happens when the pixel
contract is violated. It is WPF, so it builds and runs on Windows only.

`tests/CvInspect.Avalonia.Tests` puts the Avalonia controls on Avalonia's headless platform with
Skia drawing — no window, no GPU — reads back the rendered frame, and drives the toolbar, pointer
and editor inputs. It is an xunit v3 project (the headless test extension is built on v3), so it is
a separate project from the v2 suites.

On platforms other than Windows run the core and Avalonia suites by project:
`dotnet test tests/CvInspect.Tests` and `dotnet test tests/CvInspect.Avalonia.Tests`. CI runs the
core suite and the Avalonia headless suite on both Windows and Linux (the Linux leg uses
`OpenCvSharp5.official.runtime.linux-x64`), and the WPF suite on Windows.

## Limits

Read these before adopting — they are real, and they are not going away soon.

- **Template matching is intensity correlation, not geometric matching.** Scores degrade under
  occlusion and strong non-linear lighting; rotation and scale are stepped searches (angle
  refined to sub-step, scale on a grid); circular (masked) templates cost about 6× rectangular
  ones (measured with OpenCV 4.x; not re-measured on 5.1); everything runs on the CPU (`Parallel.For`, capped by `CvParallel.MaxThreads` — see
  [Threads](#threads)), there is no GPU path.
- **Calipers need a starting pose.** Line and circle finders search only within the caliper
  length around the taught geometry — a pattern finder or fixture has to bring them close first.
  The Hough circle finder is the only global search.
- **8-bit only through acquisition and display.** `CamFrame` and `CvDispCtrl` carry Mono8/Bgr24/
  Bgra32; 16-bit sensor data is folded to 8 bits at the adapter. Individual core tools may accept
  other depths, but nothing around them does — and the calipers, with the line and circle finders built
  on them, read only the first byte of each pixel (see [Threads](#threads)).
- **USB webcam identity is verified on Windows only.** `CamOpt.SerialNumber` selects a webcam by VID/PID or
  instance id; the Windows path was checked (with the OpenCV 4.x runtime, up to 0.36; not re-run on 5.1) on a
  two-camera PC (different models, three backends) and a one-camera PC, the Linux path has no hardware run at all, and macOS is unsupported. Backend availability
  differs per PC: on the one-camera PC the DirectShow backend could not open the camera by index at all
  while Media Foundation (what `any` picks) could — leave `backend=` at its default unless you have measured.
- **The Avalonia display is new.** The core and Imaging packages are
  cross-platform; `CvInspect.Wpf` and its off-screen test suite build on Windows alone.
  `CvInspect.Avalonia` is first released in 0.34. Its test suite runs headless in CI on Windows and
  Linux: Skia drawing into an off-screen frame, input raised by the tests. Beyond that, one consumer
  has run it (a 0.34 build, before the OpenCvSharp5 move) in a real window on one Windows development PC, with a live camera and the mouse. It has
  not been run on a Linux desktop, on a known GPU renderer or on a high-DPI screen, and macOS is not
  verified at all. Its own limits (frame upload cost, Smart App Control, Avalonia's build telemetry)
  are in its [README](https://github.com/cmir79/CvInspect/blob/main/src/CvInspect.Avalonia/README.md#limits).
- **GigE has hours, not years, behind it.** Monochrome and colour cameras from two vendors have been
  streamed end-to-end — a monochrome pair on a bench, a colour pair on an inspection line — but that
  is hours of run time, not months. Bayer is demosaiced to Bgr24, packed 10/12-bit is folded to 8,
  vendor-specific features are not exposed.
- **It is a toolkit, not a framework.** No tool chain, recipe persistence or run history; no
  pixel-to-millimetre calibration beyond scalar resolution fields; no lens distortion correction;
  no OCR, deep learning or 3D.
- **0.x API.** Breaking changes have happened (the `CvDispCtrl.Frame` type changed in 0.16.0; 0.37 moves to
  OpenCvSharp5, drops `netstandard2.1` and replaces `ViOverlayColor` with `ViColor`) and
  will happen again before 1.0 — pin versions. **What changed in each release is on the
  [Releases page](https://github.com/cmir79/CvInspect/releases)**, one entry per version; read the
  entries between the version you are on and the one you are moving to. `main` always holds the latest
  release and every release is a `v*` tag on it; work happens on `dev` and reaches `main` through a
  release pull request.
- **Tests are a regression harness, not coverage.** Each case pins a defect that was actually
  seen (the OpenCV drift canary aside — see [Tests](#tests)); accuracy figures quoted above come from synthetic scenes.
- **Comments are Korean.** READMEs are English; XML documentation (what IntelliSense shows) is
  Korean. Contributions in either language are fine.
- **The native OpenCV runtime is your choice**, and both suggested runtimes carry LGPL FFmpeg — a
  separate codec DLL in the Windows runtime, linked statically into `libOpenCvSharpExtern.so` in the
  full Linux package — see [THIRD-PARTY-NOTICES.md](https://github.com/cmir79/CvInspect/blob/main/THIRD-PARTY-NOTICES.md).

## License

Apache-2.0. Not affiliated with OpenCV or OpenCvSharp.
Dependency licences and trademark notes: [THIRD-PARTY-NOTICES.md](https://github.com/cmir79/CvInspect/blob/main/THIRD-PARTY-NOTICES.md).
