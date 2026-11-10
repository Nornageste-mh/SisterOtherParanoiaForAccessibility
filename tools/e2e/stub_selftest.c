/*
 * stub_selftest.c -- 语音捕获桩的离线单测（不启动游戏、不碰 NVDA）
 *
 * 做三件事：
 *   1) LoadLibrary 加载编译好的 nvdaControllerClient.dll（桩），GetProcAddress 校验 7 个导出都在；
 *   2) 依次调用 testIfRunning / speakText / cancelSpeech / speakSsml / brailleMessage /
 *      getProcessId / setOnSsmlMarkReachedCallback，确认返回值都是 0（成功）；
 *   3) 回读桩写出的日志文件，确认出现了自检时传入的那句话 —— 证明「调用 -> 落盘」这条路是通的。
 *
 * 用法：
 *   stub_selftest.exe <nvdaControllerClient.dll 的路径> <日志路径>
 * 退出码 0 = 全部通过；非 0 = 失败（每一条会打印 FAIL 原因）。
 */

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdio.h>
#include <string.h>
#include <wchar.h>

typedef int (__stdcall *fn_void)(void);
typedef int (__stdcall *fn_speak)(const wchar_t *);
typedef int (__stdcall *fn_ssml)(const wchar_t *, int, int, int);
typedef int (__stdcall *fn_getpid)(unsigned long *);
typedef int (__stdcall *fn_setcb)(void *);

static int g_fail = 0;

static void check(const char *what, int ok)
{
    printf("%s %s\n", ok ? "PASS" : "FAIL", what);
    if (!ok) g_fail++;
}

static int file_contains_utf8(const wchar_t *path, const wchar_t *needle)
{
    FILE *f = _wfopen(path, L"rb");
    if (!f) return 0;
    fseek(f, 0, SEEK_END);
    long n = ftell(f);
    fseek(f, 0, SEEK_SET);
    if (n <= 0 || n > 8 * 1024 * 1024) { fclose(f); return 0; }
    char *buf = (char *)malloc((size_t)n + 1);
    if (!buf) { fclose(f); return 0; }
    size_t got = fread(buf, 1, (size_t)n, f);
    buf[got] = 0;
    fclose(f);

    int     need = WideCharToMultiByte(CP_UTF8, 0, needle, -1, NULL, 0, NULL, NULL);
    char   *nb = (char *)malloc((size_t)(need > 0 ? need : 1));
    if (!nb) { free(buf); return 0; }
    if (need > 0) WideCharToMultiByte(CP_UTF8, 0, needle, -1, nb, need, NULL, NULL);
    else nb[0] = 0;

    int found = (strstr(buf, nb) != NULL);
    free(nb);
    free(buf);
    return found;
}

int wmain(int argc, wchar_t **argv)
{
    SetConsoleOutputCP(CP_UTF8);

    if (argc < 2) {
        printf("usage: stub_selftest.exe <nvdaControllerClient.dll> [logPath]\n");
        return 2;
    }
    const wchar_t *dllPath = argv[1];
    wchar_t logPath[MAX_PATH * 2];
    logPath[0] = 0;

    if (argc >= 3) {
        wcscpy(logPath, argv[2]);
        SetEnvironmentVariableW(L"SOP_E2E_SPEECH_LOG", logPath);
        DeleteFileW(logPath);
    } else {
        DWORD n = GetEnvironmentVariableW(L"SOP_E2E_SPEECH_LOG", logPath, MAX_PATH * 2);
        if (n == 0) wcscpy(logPath, L"");
    }

    printf("== stub selftest ==\n");
    printf("dll = %ls\n", dllPath);
    printf("log = %ls\n", logPath[0] ? logPath : L"(env default)");

    HMODULE h = LoadLibraryW(dllPath);
    if (!h) {
        printf("FAIL LoadLibrary(%ls) err=%lu\n", dllPath, (unsigned long)GetLastError());
        return 1;
    }

    /* 1) 7 个导出都必须在位（原客户端库的导出表就是这个形状） */
    static const char *names[] = {
        "nvdaController_testIfRunning",
        "nvdaController_speakText",
        "nvdaController_cancelSpeech",
        "nvdaController_speakSsml",
        "nvdaController_brailleMessage",
        "nvdaController_getProcessId",
        "nvdaController_setOnSsmlMarkReachedCallback",
    };
    void *addr[7];
    for (int i = 0; i < 7; i++) {
        addr[i] = (void *)GetProcAddress(h, names[i]);
        char line[128];
        sprintf(line, "export %s", names[i]);
        check(line, addr[i] != NULL);
    }

    /* 2) 调用（模拟模组：先问 NVDA 在不在，再说话，再取消） */
    const wchar_t *probe = L"桩自检：这是一句不会被真的念出来的话。";
    if (addr[0]) {
        int rc = ((fn_void)addr[0])();
        check("testIfRunning() == 0", rc == 0);
    }
    if (addr[1]) {
        int rc = ((fn_speak)addr[1])(probe);
        check("speakText() == 0", rc == 0);
    }
    if (addr[2]) {
        int rc = ((fn_void)addr[2])();
        check("cancelSpeech() == 0", rc == 0);
    }
    if (addr[3]) {
        int rc = ((fn_ssml)addr[3])(L"<speak>ssml self test</speak>", 0, 0, 0);
        check("speakSsml() == 0", rc == 0);
    }
    if (addr[4]) {
        int rc = ((fn_speak)addr[4])(L"braille self test");
        check("brailleMessage() == 0", rc == 0);
    }
    if (addr[5]) {
        unsigned long pid = 0;
        int rc = ((fn_getpid)addr[5])(&pid);
        check("getProcessId() == 0", rc == 0);
        check("getProcessId() 填了自己的 pid", pid == (unsigned long)GetCurrentProcessId());
    }
    if (addr[6]) {
        int rc = ((fn_setcb)addr[6])(NULL);
        check("setOnSsmlMarkReachedCallback() == 0", rc == 0);
    }

    /* 3) 回读日志：证明「调用 -> 落盘」通了 */
    if (logPath[0]) {
        /* 桩在 fflush 后立刻可见；保险起见稍等一小会儿 */
        int found = 0;
        for (int i = 0; i < 20 && !found; i++) {
            found = file_contains_utf8(logPath, probe);
            if (!found) Sleep(50);
        }
        check("日志里出现 speakText 的原文", found);
        check("日志里出现 INIT 头（证明加载的是这份 DLL）", file_contains_utf8(logPath, L"\tINIT\t"));
        check("日志里出现 CANCEL", file_contains_utf8(logPath, L"\tCANCEL"));
        check("日志里出现 PROBE", file_contains_utf8(logPath, L"\tPROBE"));
    } else {
        printf("SKIP 未指定日志路径，跳过回读校验\n");
    }

    FreeLibrary(h);

    if (g_fail == 0) printf("== ALL PASS ==\n");
    else             printf("== FAILED: %d ==\n", g_fail);
    return g_fail == 0 ? 0 : 1;
}
