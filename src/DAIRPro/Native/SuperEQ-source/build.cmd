@echo off
call "C:\Program Files\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars64.bat" >nul
if errorlevel 1 exit /b 1
cl /nologo /LD /O2 /EHsc /fp:precise /MT /std:c++17 adapter.cpp /link /OUT:SuperEQ.dll
