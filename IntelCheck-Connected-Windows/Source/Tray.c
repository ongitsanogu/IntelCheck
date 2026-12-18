#define _UNICODE
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <shellapi.h>
#include <wchar.h>
#include <stdlib.h>
#include "TrayIcon.h"

enum { OPEN_UI=1, SCAN=2, PAUSE=3, QUIT_APP=4, INIT=5 };
static const wchar_t hostClass[]=L"IntelCheck.Personal.Tray.v1";
static const wchar_t uiTag[]=L"IntelCheck.Personal.UI.v1";
static NOTIFYICONDATAW icon;
static wchar_t exe[MAX_PATH], schedule[MAX_PATH];
static UINT callback, taskbarCreated;
static HANDLE worker;
static HWND host;
static int pending;
static ULONGLONG retryAfter;

static BOOL CALLBACK locate(HWND w, LPARAM arg){
 if(GetPropW(w,uiTag)){*(HWND*)arg=w;return FALSE;}return TRUE;
}
static HWND findUI(void){HWND w=NULL;EnumWindows(locate,(LPARAM)&w);return w;}
static void invoke(int command){
 HWND ui=findUI();if(ui){PostMessageW(ui,callback,command,0);return;}
 if(worker && WaitForSingleObject(worker,0)==WAIT_TIMEOUT){if(command==OPEN_UI||command==PAUSE){pending=command;SetTimer(host,2,120,NULL);}return;}
 if(worker){CloseHandle(worker);worker=NULL;}
 const wchar_t *arg=command==SCAN?L"--scan-hidden":command==PAUSE?L"--pause-hidden":command==INIT?L"--init-hidden":L"--open";
 wchar_t cmd[MAX_PATH+64];swprintf(cmd,sizeof(cmd)/sizeof(*cmd),L"\"%ls\" %ls",exe,arg);
 STARTUPINFOW si={sizeof(si)};PROCESS_INFORMATION pi={0};
 if(CreateProcessW(exe,cmd,NULL,NULL,FALSE,0,NULL,NULL,&si,&pi)){worker=pi.hProcess;CloseHandle(pi.hThread);}
}
static int readSchedule(int *paused,ULONGLONG *due,ULONGLONG *expiry){
 HANDLE h=CreateFileW(schedule,GENERIC_READ,FILE_SHARE_READ|FILE_SHARE_WRITE|FILE_SHARE_DELETE,NULL,OPEN_EXISTING,0,NULL);
 if(h==INVALID_HANDLE_VALUE)return 0;
 char buf[80]={0};DWORD n=0;BOOL ok=ReadFile(h,buf,sizeof(buf)-1,&n,NULL);CloseHandle(h);
 if(!ok||n<3)return 0;*paused=buf[0]=='1';char *end=NULL;*due=strtoull(buf+2,&end,10);
 if(expiry)*expiry=(end && *end==' ')?strtoull(end+1,NULL,10):0;return 1;
}
static void tick(void){
 KillTimer(host,1);
 int paused=0;ULONGLONG due=0,expiry=0;
 if(!readSchedule(&paused,&due,&expiry)){SetTimer(host,1,60000,NULL);invoke(INIT);return;}
 FILETIME t;GetSystemTimeAsFileTime(&t);ULARGE_INTEGER now;now.LowPart=t.dwLowDateTime;now.HighPart=t.dwHighDateTime;
 if(paused)due=0;
 int cleanup=expiry && (!due || expiry<due);
 if(cleanup)due=expiry;
 if(!due)return;
 if(now.QuadPart>=due){SetTimer(host,1,60000,NULL);if(GetTickCount64()>=retryAfter){retryAfter=GetTickCount64()+60000;invoke(cleanup?INIT:SCAN);}return;}
 ULONGLONG ms=(due-now.QuadPart+9999)/10000;
 SetTimer(host,1,(UINT)(ms>USER_TIMER_MAXIMUM?USER_TIMER_MAXIMUM:ms),NULL);
}
static LRESULT CALLBACK dispatch(HWND w,UINT msg,WPARAM wp,LPARAM lp){
 if(msg==WM_APP+8||msg==WM_TIMECHANGE||msg==WM_POWERBROADCAST){SetTimer(w,1,500,NULL);return 0;}
 if(msg==taskbarCreated){Shell_NotifyIconW(NIM_ADD,&icon);return 0;}
 if(msg==WM_APP+1){
  if(lp==WM_LBUTTONDBLCLK){invoke(OPEN_UI);return 0;}
  if(lp==WM_RBUTTONUP||lp==WM_CONTEXTMENU){
   POINT p;GetCursorPos(&p);int paused=0;ULONGLONG due=0;readSchedule(&paused,&due,NULL);
   HMENU menu=CreatePopupMenu();AppendMenuW(menu,MF_STRING,OPEN_UI,L"Open IntelCheck");AppendMenuW(menu,MF_STRING,SCAN,L"Scan now");AppendMenuW(menu,MF_STRING,PAUSE,paused?L"Resume monitoring":L"Pause monitoring");AppendMenuW(menu,MF_SEPARATOR,0,NULL);AppendMenuW(menu,MF_STRING,QUIT_APP,L"Quit");
   SetForegroundWindow(w);int cmd=TrackPopupMenu(menu,TPM_RETURNCMD|TPM_RIGHTBUTTON,p.x,p.y,0,w,NULL);DestroyMenu(menu);PostMessageW(w,WM_NULL,0,0);
   if(cmd==QUIT_APP){HWND ui=findUI();if(ui)PostMessageW(ui,callback,QUIT_APP,0);DestroyWindow(w);}else if(cmd)invoke(cmd);
  }return 0;
 }
 if(msg==WM_TIMER){if(wp==2){int command=pending;pending=0;KillTimer(w,2);if(command)invoke(command);}else tick();return 0;}
 if(msg==WM_DESTROY){Shell_NotifyIconW(NIM_DELETE,&icon);PostQuitMessage(0);return 0;}
 return DefWindowProcW(w,msg,wp,lp);
}
int WINAPI wWinMain(HINSTANCE inst,HINSTANCE prev,PWSTR args,int show){
 HANDLE lock=CreateMutexW(NULL,TRUE,L"Local\\IntelCheck.Personal.Tray.v1");if(!lock||GetLastError()==ERROR_ALREADY_EXISTS)return 0;
 SetProcessWorkingSetSizeEx(GetCurrentProcess(),128*1024,9*1024*1024,QUOTA_LIMITS_HARDWS_MAX_ENABLE);
 DWORD len=GetModuleFileNameW(NULL,exe,MAX_PATH);if(!len||len>=MAX_PATH-24)return 1;
 wchar_t *name=wcsrchr(exe,L'\\');if(!name)return 1;wcscpy(name+1,L"IntelCheck.exe");
 DWORD env=GetEnvironmentVariableW(L"INTELCHECK_DATA_DIR",schedule,MAX_PATH);if(env){if(env>MAX_PATH-16)return 1;wcscat(schedule,L"\\schedule.txt");}else{env=GetEnvironmentVariableW(L"LOCALAPPDATA",schedule,MAX_PATH);if(!env||env>MAX_PATH-32)return 1;wcscat(schedule,L"\\IntelCheck\\schedule.txt");}
 callback=RegisterWindowMessageW(L"IntelCheck.Personal.Command.v1");taskbarCreated=RegisterWindowMessageW(L"TaskbarCreated");
 WNDCLASSW wc={0};wc.lpfnWndProc=dispatch;wc.hInstance=inst;wc.lpszClassName=hostClass;RegisterClassW(&wc);
 HWND w=CreateWindowExW(WS_EX_TOOLWINDOW,hostClass,L"",WS_POPUP,0,0,0,0,NULL,NULL,inst,NULL);if(!w)return 1;host=w;
 icon.cbSize=sizeof(icon);icon.hWnd=w;icon.uID=1;icon.uFlags=NIF_MESSAGE|NIF_ICON|NIF_TIP;icon.uCallbackMessage=WM_APP+1;
 icon.hIcon=CreateIconFromResourceEx((PBYTE)trayIconData,sizeof(trayIconData),TRUE,0x30000,GetSystemMetrics(SM_CXSMICON),GetSystemMetrics(SM_CYSMICON),LR_DEFAULTCOLOR);wcscpy(icon.szTip,L"IntelCheck");Shell_NotifyIconW(NIM_ADD,&icon);
 SetTimer(w,1,1000,NULL);MSG m;while(GetMessageW(&m,NULL,0,0)>0){TranslateMessage(&m);DispatchMessageW(&m);}
 if(worker)CloseHandle(worker);if(icon.hIcon)DestroyIcon(icon.hIcon);CloseHandle(lock);return 0;
}
