using System.Reflection;
using System.Runtime.InteropServices;

[assembly: AssemblyTitle("AstroSense Box (ASCOM Local Server)")]
[assembly: AssemblyDescription("AstroSense Box — 10Micron GM1000HPS V2 Remote Reset, Weather (BME280), GPS & Direct TCP:3490 Sync")]
[assembly: AssemblyConfiguration("")]
[assembly: AssemblyCompany("Patrick Wood")]
[assembly: AssemblyProduct("AstroSense Box")]
[assembly: AssemblyCopyright("Copyright (c) 2026 Patrick Wood")]
[assembly: AssemblyTrademark("")]
[assembly: AssemblyCulture("")]

// Local Server controls COM visibility explicitly per exported driver class
[assembly: ComVisible(false)]
[assembly: Guid("A9E7D412-5C8B-4F31-9B10-10A1C0D00002")]

[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]
