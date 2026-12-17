// LarpKeys - a small helper for larp v1.3.1 with Kerosene. larp loads it from mods\ at its start.
//
// 1. F5 opens the Kerosene menu. larp's own F5 is "force on-foot": W and S stop being the gas and the brake until you
//    leave the car. larp gets that key as a window message only, so the message is taken out of the window's queue
//    here and F4 (Kerosene's menu key under larp) is pressed in its place.
// 2. Vehicle camera auto-center starts off. larp's F8 saves what it changes to in controls.ini; that one line is put
//    back before larp reads the file.
// 3. F8 does nothing in larp: its window message is taken out too, so auto-center can't be switched on by accident.
//
// LarpKeys.ini beside the DLL: [keys] f5_opens_menu=1|0, f8_off=1|0   [camera] auto_center_off_at_start=1|0
// To remove it: delete LarpKeys.dll and LarpKeys.ini.
#include <windows.h>
#include <stdio.h>
#include <string.h>

#define KEY_FROM VK_F5
#define KEY_TO VK_F4
#define MAX_HOOKS 8

static HMODULE g_module;
static WCHAR g_dir[MAX_PATH];
static BOOL g_f5 = TRUE, g_f8 = TRUE;  // LarpKeys.ini
static HANDLE g_press;  // set by the hook, answered by the thread
static struct { DWORD tid; HHOOK hook; } g_hooks[MAX_HOOKS];

static void send_key(BOOL up) {
    INPUT in;
    ZeroMemory(&in, sizeof in);
    in.type = INPUT_KEYBOARD;
    in.ki.wVk = KEY_TO;
    in.ki.wScan = (WORD)MapVirtualKeyW(KEY_TO, MAPVK_VK_TO_VSC);
    in.ki.dwFlags = up ? KEYEVENTF_KEYUP : 0;
    SendInput(1, &in, sizeof in);
}

static LRESULT CALLBACK on_message(int code, WPARAM removed, LPARAM lp) {
    if (code == HC_ACTION) {
        MSG* m = (MSG*)lp;
        const BOOL f5 = g_f5 && m->wParam == KEY_FROM, f8 = g_f8 && m->wParam == VK_F8;
        if ((f5 || f8) && (m->message == WM_KEYDOWN || m->message == WM_KEYUP)) {
            // A first press, not its repeats (bit 30). With Alt held it would be WM_SYSKEYDOWN: never Alt+F4.
            if (f5 && removed == PM_REMOVE && m->message == WM_KEYDOWN && !(m->lParam & (1 << 30))) SetEvent(g_press);
            m->message = WM_NULL;  // larp doesn't see the key
            m->wParam = 0;
            m->lParam = 0;
        }
    }
    return CallNextHookEx(NULL, code, removed, lp);
}

static void hook_thread(DWORD tid) {
    int i;
    for (i = 0; i < MAX_HOOKS && g_hooks[i].tid; ++i)
        if (g_hooks[i].tid == tid) return;
    if (i == MAX_HOOKS) return;
    HHOOK h = SetWindowsHookExW(WH_GETMESSAGE, on_message, NULL, tid);
    if (!h) return;
    g_hooks[i].tid = tid;
    g_hooks[i].hook = h;
}

static BOOL in_front(DWORD* tid) {
    DWORD pid = 0;
    HWND w = GetForegroundWindow();
    *tid = w ? GetWindowThreadProcessId(w, &pid) : 0;
    return *tid && pid == GetCurrentProcessId();
}

static DWORD WINAPI watch(LPVOID unused) {
    (void)unused;
    for (;;) {  // the game's window is whichever window of this process is in front
        DWORD tid;
        if (WaitForSingleObject(g_press, 250) == WAIT_OBJECT_0) {
            if (in_front(&tid) && !(GetAsyncKeyState(VK_MENU) & 0x8000)) {
                send_key(FALSE);
                Sleep(100);  // ViceHook looks at the keys once a frame
                send_key(TRUE);
            }
        } else if (in_front(&tid)) {
            hook_thread(tid);
        }
    }
}

// The line "vehicle_auto_center = ..." of controls.ini made "= 0". Everything else in the file stays byte for byte.
// Returns 1 changed, 0 nothing to do, -1 failed (the file is as it was).
int auto_center_off(const WCHAR* path) {
    static const char name[] = "vehicle_auto_center";
    static char buf[65536], out[65536 + 8];
    WCHAR tmp[MAX_PATH + 16];
    DWORD n = 0, wrote = 0;
    HANDLE f = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
    if (f == INVALID_HANDLE_VALUE) return 0;
    BOOL ok = ReadFile(f, buf, sizeof buf - 1, &n, NULL);
    CloseHandle(f);
    if (!ok) return -1;
    if (n >= sizeof buf - 1) return -1;  // not a controls.ini we know
    buf[n] = 0;
    if (strlen(buf) != n) return -1;     // not plain text
    for (char* line = buf; line; line = strchr(line, '\n') ? strchr(line, '\n') + 1 : NULL) {
        char* p = line + strspn(line, " \t");
        if (_strnicmp(p, name, sizeof name - 1)) continue;
        p += sizeof name - 1;
        p += strspn(p, " \t");
        if (*p != '=') continue;
        ++p;
        p += strspn(p, " \t");
        size_t len = strcspn(p, " \t\r\n;#");
        if (len == 1 && *p == '0') return 0;
        size_t head = (size_t)(p - buf), tail = n - head - len;
        memcpy(out, buf, head);
        out[head] = '0';
        memcpy(out + head + 1, p + len, tail);
        DWORD size = (DWORD)(head + 1 + tail);
        if (_snwprintf_s(tmp, MAX_PATH + 16, _TRUNCATE, L"%s.larpkeys", path) < 0) return -1;
        f = CreateFileW(tmp, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL);
        if (f == INVALID_HANDLE_VALUE) return -1;
        ok = WriteFile(f, out, size, &wrote, NULL) && wrote == size;
        CloseHandle(f);
        if (ok) ok = MoveFileExW(tmp, path, MOVEFILE_REPLACE_EXISTING);
        if (!ok) DeleteFileW(tmp);
        return ok ? 1 : -1;
    }
    return 0;
}

#ifdef LARPKEYS_TEST
int test_pressed(void) { return WaitForSingleObject(g_press, 0) == WAIT_OBJECT_0; }
void test_hook(void) { if (!g_press) g_press = CreateEventW(NULL, FALSE, FALSE, NULL); hook_thread(GetCurrentThreadId()); }
#else
BOOL WINAPI DllMain(HINSTANCE inst, DWORD reason, LPVOID reserved) {
    (void)reserved;
    if (reason == DLL_PROCESS_ATTACH) {
        WCHAR ini[MAX_PATH + 32], controls[MAX_PATH + 32];
        g_module = inst;
        DisableThreadLibraryCalls(inst);
        DWORD n = GetModuleFileNameW(inst, g_dir, MAX_PATH);
        WCHAR* slash = n && n < MAX_PATH ? wcsrchr(g_dir, L'\\') : NULL;
        if (!slash) return TRUE;
        *slash = 0;
        _snwprintf_s(ini, MAX_PATH + 32, _TRUNCATE, L"%s\\LarpKeys.ini", g_dir);
        _snwprintf_s(controls, MAX_PATH + 32, _TRUNCATE, L"%s\\..\\controls.ini", g_dir);
        if (GetPrivateProfileIntW(L"camera", L"auto_center_off_at_start", 1, ini)) auto_center_off(controls);
        g_f5 = GetPrivateProfileIntW(L"keys", L"f5_opens_menu", 1, ini) != 0;
        g_f8 = GetPrivateProfileIntW(L"keys", L"f8_off", 1, ini) != 0;
        if (g_f5 || g_f8) {
            HMODULE self;  // never unloaded: the thread and the hook live as long as the game
            GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_PIN | GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS, (LPCWSTR)&g_dir, &self);
            g_press = CreateEventW(NULL, FALSE, FALSE, NULL);
            HANDLE t = g_press ? CreateThread(NULL, 0, watch, NULL, 0, NULL) : NULL;
            if (t) CloseHandle(t);
        }
    }
    return TRUE;
}
#endif
