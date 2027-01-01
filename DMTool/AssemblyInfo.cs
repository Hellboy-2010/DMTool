using System.Runtime.InteropServices;

// Windows-Bibliotheken nur aus dem Systemordner laden. Sonst könnte eine gleichnamige DLL,
// die z.B. neben der EXE im Download-Ordner liegt, untergeschoben werden.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
