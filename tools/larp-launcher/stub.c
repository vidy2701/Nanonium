// Larp Launcher.exe: starts bin\launcher\Larp Launcher.ps1 with Windows PowerShell, without a console window.
#include <windows.h>
#include <wchar.h>
int WINAPI wWinMain(HINSTANCE inst, HINSTANCE prev, PWSTR args, int show) {
    (void)inst; (void)prev; (void)args; (void)show;
    WCHAR dir[MAX_PATH], cmd[3 * MAX_PATH], ps[MAX_PATH];
    DWORD n = GetModuleFileNameW(NULL, dir, MAX_PATH);
    WCHAR* slash = (n && n < MAX_PATH) ? wcsrchr(dir, L'\\') : NULL;
    if (!slash) return 1;
    *slash = 0;
    if (!GetSystemDirectoryW(ps, MAX_PATH)) return 1;
    _snwprintf_s(cmd, 3 * MAX_PATH, _TRUNCATE,
        L"\"%s\\WindowsPowerShell\\v1.0\\powershell.exe\" -NoProfile -ExecutionPolicy Bypass -STA -WindowStyle Hidden -File \"%s\\bin\\launcher\\Larp Launcher.ps1\"",
        ps, dir);
    STARTUPINFOW si; PROCESS_INFORMATION pi;
    ZeroMemory(&si, sizeof si); si.cb = sizeof si;
    if (!CreateProcessW(NULL, cmd, NULL, NULL, FALSE, CREATE_NO_WINDOW, NULL, dir, &si, &pi)) {
        MessageBoxW(NULL, L"Could not start Windows PowerShell for the launcher.", L"Larp Launcher", MB_ICONERROR);
        return 1;
    }
    CloseHandle(pi.hThread); CloseHandle(pi.hProcess);
    return 0;
}
