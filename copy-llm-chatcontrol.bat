@echo off
setlocal enabledelayedexpansion
chcp 65001 >nul

rem ===========================================================================
rem  Copy the CodeEditor2 chat UI sources into the standalone SimpleLLMAgent app.
rem
rem    FROM : CodeEditor2\CodeEditor2\LLM\
rem    TO   : SimpleLLMAgent\LLM\
rem
rem  The files are copied VERBATIM (no retyping), then the namespace
rem  "CodeEditor2.LLM" is rewritten to "SimpleLLMAgent.LLM" so the copies
rem  compile inside this app. Everything else (editor APIs, icons, project
rem  model) is adapted by hand afterwards - this script only does the copy
rem  and the mechanical rename.
rem
rem  Safe to re-run: it overwrites the targets every time.
rem ===========================================================================

set "ROOT=%~dp0"
set "SRC=%ROOT%CodeEditor2\CodeEditor2\LLM"
set "DST=%ROOT%SimpleLLMAgent\LLM"

echo.
echo Source : %SRC%
echo Target : %DST%
echo.

if not exist "%SRC%\ChatControl.axaml.cs" (
    echo [ERROR] Source folder not found. Run this .bat from the repository root.
    echo         Missing: %SRC%\ChatControl.axaml.cs
    goto :fail
)

if not exist "%DST%"        mkdir "%DST%"
if not exist "%DST%\Tools"  mkdir "%DST%\Tools"

set /a COPIED=0
set /a MISSING=0

rem ---------------------------------------------------------------------------
rem  Chat UI core
rem ---------------------------------------------------------------------------
for %%F in (
    ChatControl.axaml
    ChatControl.axaml.cs
    ChatControl.ToolCallHint.cs
    ChatItem.cs
    ChatMessageWrapper.cs
    ILLMChatFrontEnd.cs
    InputItem.cs
    LLMAgent.cs
    MarkdownTextItem.cs
    ToolCallHeaderFormatter.cs
) do (
    if exist "%SRC%\%%F" (
        copy /Y "%SRC%\%%F" "%DST%\%%F" >nul
        echo   [copy] %%F
        set /a COPIED+=1
    ) else (
        echo   [MISS] %%F  ^(not in source^)
        set /a MISSING+=1
    )
)

rem ---------------------------------------------------------------------------
rem  Tool implementations
rem ---------------------------------------------------------------------------
for %%F in ("%SRC%\Tools\*.cs") do (
    copy /Y "%%~fF" "%DST%\Tools\%%~nxF" >nul
    echo   [copy] Tools\%%~nxF
    set /a COPIED+=1
)

echo.
echo Copied %COPIED% file(s), %MISSING% missing.

rem ---------------------------------------------------------------------------
rem  Namespace rewrite:  CodeEditor2.LLM  ->  SimpleLLMAgent.LLM
rem
rem  Order matters: the longer namespace (CodeEditor2.LLM.Tools) must be
rem  replaced first, otherwise the shorter rule would produce
rem  "SimpleLLMAgent.LLM.Tools" incorrectly nested.
rem ---------------------------------------------------------------------------
echo.
echo Rewriting namespaces...

rem  IMPORTANT (encoding): the sources contain Japanese comments. Windows
rem  PowerShell 5.1 defaults to the ANSI code page for both Get-Content and
rem  Set-Content, which would silently mangle them. Both calls therefore pass
rem  -Encoding UTF8 explicitly.
powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "$dst = '%DST%';" ^
  "$files = Get-ChildItem -LiteralPath $dst -Recurse -File -Include *.cs,*.axaml;" ^
  "$n = 0;" ^
  "foreach ($f in $files) {" ^
  "  $t = Get-Content -Raw -Encoding UTF8 -LiteralPath $f.FullName;" ^
  "  if ($null -eq $t) { $t = ''; }" ^
  "  $o = $t;" ^
  "  $t = $t -creplace 'CodeEditor2\.LLM\.Tools', 'SimpleLLMAgent.LLM.Tools';" ^
  "  $t = $t -creplace 'CodeEditor2\.LLM', 'SimpleLLMAgent.LLM';" ^
  "  if ($t -ne $o) {" ^
  "    [System.IO.File]::WriteAllText($f.FullName, $t, (New-Object System.Text.UTF8Encoding($false)));" ^
  "    Write-Host ('  [ns] ' + $f.Name);" ^
  "    $n++;" ^
  "  }" ^
  "}" ^
  "Write-Host ('  ' + $n + ' file(s) rewritten.');"

if errorlevel 1 (
    echo [WARN] Namespace rewrite failed. Files were copied but still say CodeEditor2.LLM.
)

echo.
echo ---------------------------------------------------------------------------
echo Done. Still to adapt by hand (not done by this script):
echo   - AjkAvaloniaLibs.Libs.Icons            -^> SimpleLLMAgent.Libs.Icons
echo   - AjkAvaloniaLibs.Controls.LiveMarkdown -^> SimpleLLMAgent.LLM.MarkdownView
echo   - AvaloniaEdit TextEditor              -^> TextBox
echo   - CodeEditor2.Controller.AppendLog     -^> local log
echo   - CodeEditor2.Data.Project             -^> SimpleLLMAgent.LLM.Tools.Workspace
echo   - CodeEditor2.* popup menu / Data.*    -^> removed
echo ---------------------------------------------------------------------------
echo.
pause
exit /b 0

:fail
echo.
pause
exit /b 1
