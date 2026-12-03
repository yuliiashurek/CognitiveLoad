Option Explicit
Dim files, shell, root, script, command
Set files = CreateObject("Scripting.FileSystemObject")
Set shell = CreateObject("WScript.Shell")
root = files.GetParentFolderName(WScript.ScriptFullName)
script = files.BuildPath(root, "scripts\development-gui.ps1")
command = "powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File """ & script & """"
shell.Run command, 0, False
