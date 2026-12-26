Option Explicit
Dim fso, shell, tools, command, result
Set fso = CreateObject("Scripting.FileSystemObject")
Set shell = CreateObject("WScript.Shell")
shell.Environment("PROCESS")("LCT_NO_PAUSE") = "1"
tools = fso.GetParentFolderName(WScript.ScriptFullName)
command = "cmd.exe /c " & Chr(34) & tools & "\app.cmd" & Chr(34)
result = shell.Run(command, 0, True)
If result <> 0 Then
    MsgBox "Startup failed. Run tools\build.cmd to see the build error.", vbExclamation, "Live Caption Translator"
End If
