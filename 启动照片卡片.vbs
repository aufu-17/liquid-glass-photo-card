Option Explicit

Dim fso, shell, baseDir, exePath
Set fso = CreateObject("Scripting.FileSystemObject")
Set shell = CreateObject("WScript.Shell")

baseDir = fso.GetParentFolderName(WScript.ScriptFullName)
exePath = fso.BuildPath(baseDir, "DesktopImageDisplay.exe")

If Not fso.FileExists(exePath) Then
    MsgBox "DesktopImageDisplay.exe was not found next to this launcher.", 16, "Photo Card"
    WScript.Quit 1
End If

shell.CurrentDirectory = baseDir
shell.Run """" & exePath & """", 0, False
