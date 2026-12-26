Option Explicit
On Error Resume Next
Dim fso, shell, folder, dll, command
Set fso = CreateObject("Scripting.FileSystemObject")
Set shell = CreateObject("WScript.Shell")
folder = fso.GetParentFolderName(WScript.ScriptFullName)
dll = folder & "\LiveCaptionTranslator.dll"
command = "dotnet " & Chr(34) & dll & Chr(34)
shell.Run command, 0, False
If Err.Number <> 0 Then
    MsgBox "Could not start. Install the .NET 8 Desktop Runtime (x64) first.", vbExclamation, "Live Caption Translator"
End If
