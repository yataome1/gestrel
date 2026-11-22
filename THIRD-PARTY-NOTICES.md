# Third-party notices

## Runtime dependencies

The shipped programs use only the .NET 10 runtime libraries (MIT, © .NET Foundation and contributors), which are compiled into `Gestrel.exe` (Native AOT) or come from the installed .NET Desktop Runtime for `Gestrel.Settings.exe`. No other third-party packages are distributed.

## Build and test dependencies (not distributed)

| Package | License |
| --- | --- |
| xunit, xunit.runner.visualstudio | Apache-2.0 |
| Microsoft.NET.Test.Sdk | MIT |
| coverlet.collector | MIT |

## Installer

- The setup program is built with Inno Setup (© Jordan Russell and Martijn Laan, Inno Setup License), which allows redistributing the setups it produces.
- `packaging/installer/ChineseSimplified.isl` is the user-contributed Simplified Chinese translation that the Inno Setup source tree ships at tag `is-6_7_1` (`Files/Languages/Unofficial/`), maintained by Zhenghan Yang. It's included unchanged except for an added UTF-8 byte-order mark.

## Algorithms

- The recognizer follows the published $1 Unistroke Recognizer (Wobbrock, Wilson, Li, UIST 2007) and Protractor (Li, CHI 2010) approaches. It's an independent implementation, adds a bounded rotation and a tangent-direction term, and contains no code from those projects.

Re-check this file whenever `Directory.Packages.props` changes.
