---
description: Publish DCMS as a self-contained EXE
---

This workflow publishes the DCMS WPF application as a single self-contained executable for Windows x64.

1. Navigate to the project directory
// turbo
2. Publish the application
   ```powershell
   cd d:\MO-Gamal\Projects\DCMS\src\DCMS.WPF
   dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o d:\MO-Gamal\Projects\DCMS\publish
   ```

3. The output will be in `d:\MO-Gamal\Projects\DCMS\publish`
