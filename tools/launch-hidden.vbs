Option Explicit
Dim fso, shell, root, dll, dotnet, command
Set fso = CreateObject("Scripting.FileSystemObject")
Set shell = CreateObject("WScript.Shell")
root = fso.GetParentFolderName(fso.GetParentFolderName(WScript.ScriptFullName))
dll = root & "\src\LiveCaptionTranslator.App\bin\Debug\net8.0-windows\LiveCaptionTranslator.dll"

If Not fso.FileExists(dll) Then
    MsgBox "Build output not found. Run tools\build.cmd first.", vbExclamation, "Live Caption Translator"
    WScript.Quit 1
End If

dotnet = ResolveDotnet()
If dotnet = "" Then
    MsgBox "dotnet runtime was not found on PATH. Install the .NET 8 Desktop Runtime.", vbExclamation, "Live Caption Translator"
    WScript.Quit 1
End If

command = dotnet & " " & Chr(34) & dll & Chr(34)
shell.Run command, 0, False

Function ResolveDotnet()
    Dim exec, code
    On Error Resume Next
    Set exec = shell.Exec("where dotnet")
    If Err.Number <> 0 Then
        On Error GoTo 0
        ResolveDotnet = ""
        Exit Function
    End If
    code = exec.ExitCode
    On Error GoTo 0
    If code = 0 Then
        ResolveDotnet = "dotnet"
    Else
        ResolveDotnet = ""
    End If
End Function
