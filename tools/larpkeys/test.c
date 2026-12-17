#include <windows.h>
#include <stdio.h>
int test_pressed(void); void test_hook(void); int auto_center_off(const WCHAR*);
static int seenF5, seenW, seenF8;
static LRESULT CALLBACK proc(HWND h, UINT m, WPARAM w, LPARAM l) {
    if (m==WM_KEYDOWN||m==WM_KEYUP) { if(w==VK_F5) seenF5++; if(w=='W') seenW++; if(w==VK_F8) seenF8++; }
    return DefWindowProcW(h,m,w,l);
}
static void pump(void){ MSG m; while(PeekMessageW(&m,0,0,0,PM_NOREMOVE)) { PeekMessageW(&m,0,0,0,PM_REMOVE); TranslateMessage(&m); DispatchMessageW(&m);} }
int wmain(int c, WCHAR** v) {
    if (c>1) { printf("%d\n", auto_center_off(v[1])); return 0; }
    WNDCLASSW k={0}; k.lpfnWndProc=proc; k.lpszClassName=L"lk"; RegisterClassW(&k);
    HWND h=CreateWindowW(L"lk",L"",0,0,0,10,10,HWND_MESSAGE,0,0,0);
    PostMessageW(h,WM_KEYDOWN,VK_F5,1); pump(); printf("no hook: window saw F5 %d\n",seenF5); seenF5=0;
    test_hook(); test_hook();
    PostMessageW(h,WM_KEYDOWN,VK_F5,1); PostMessageW(h,WM_KEYDOWN,VK_F5,0x40000001); PostMessageW(h,WM_KEYDOWN,'W',1);
    PostMessageW(h,WM_KEYUP,VK_F5,0); PostMessageW(h,WM_KEYDOWN,VK_F8,1); pump();
    printf("hook: F5 %d W %d F8 %d pressed %d then %d\n", seenF5, seenW, seenF8, test_pressed(), test_pressed());
    PostMessageW(h,WM_KEYDOWN,VK_F5,0x40000001); PostMessageW(h,WM_SYSKEYDOWN,VK_F5,0x20000001); pump(); printf("repeat/alt: F5 %d pressed %d\n",seenF5,test_pressed());
    return 0;
}
