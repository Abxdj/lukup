// Project-wide usings for Lukup.App.
//
// WHY THIS FILE EXISTS
// This project sets UseWindowsForms=true (for System.Drawing's Bitmap/Graphics
// and the future NotifyIcon tray icon). That has two consequences that have
// caused the same build break five separate times:
//
//   1. System.Drawing and System.Windows.Forms are added to the implicit-usings
//      set, so dozens of type names exist in two or three namespaces at once —
//      Application, Brush, Color, FontFamily, KeyEventArgs, and so on. Every new
//      file touching WPF types hits CS0104 until each name is aliased.
//   2. The WinForms implicit-usings set DROPS namespaces the default set has,
//      notably System.IO — so MemoryStream and friends fail to resolve.
//
// Fixing it per-file meant rediscovering the same problem on every new file.
// Declaring the aliases globally fixes it once for the whole project.
//
// IMPORTANT: a file-level `using X = ...` for a name aliased here is a DUPLICATE
// (CS1537), not a shadow — C# does not let a compilation unit override a global
// alias. If a file genuinely needs a different meaning for one of these names,
// remove it from this list and alias it per file everywhere instead.
//
// NOT aliased here on purpose: Point and Rectangle. Both the GDI and WPF
// versions are used legitimately in this project (physical pixels vs DIPs), so
// a project-wide default for those would hide a real distinction. Those stay
// aliased per file, where the choice is deliberate and visible.

global using System;
global using System.Collections.Generic;
global using System.IO;
global using System.Linq;
global using System.Net.Http;
global using System.Threading;
global using System.Threading.Tasks;

global using Application = System.Windows.Application;
global using Brush = System.Windows.Media.Brush;
global using Brushes = System.Windows.Media.Brushes;
global using SolidColorBrush = System.Windows.Media.SolidColorBrush;
global using Color = System.Windows.Media.Color;
global using ColorConverter = System.Windows.Media.ColorConverter;
global using FontFamily = System.Windows.Media.FontFamily;
global using Pen = System.Windows.Media.Pen;
global using KeyEventArgs = System.Windows.Input.KeyEventArgs;
global using MouseEventArgs = System.Windows.Input.MouseEventArgs;
global using MouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;
global using MessageBox = System.Windows.MessageBox;
global using Clipboard = System.Windows.Clipboard;
global using DataObject = System.Windows.DataObject;
global using Cursors = System.Windows.Input.Cursors;
global using DragEventArgs = System.Windows.DragEventArgs;
global using DragDropEffects = System.Windows.DragDropEffects;
