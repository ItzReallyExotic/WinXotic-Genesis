#include <windows.h>
static LONG active;
static int call() {
    LONG count = InterlockedIncrement(&active);
    Sleep(2);
    InterlockedDecrement(&active);
    return count == 1 ? 0 : -1;
}
extern "C" __declspec(dllexport) int ExoticAdlxGetFeatureState(int, int* supported, int* enabled) {
    *supported = 1;
    *enabled = 0;
    return call();
}
extern "C" __declspec(dllexport) int ExoticAdlxSetFeatureState(int, int) { return call(); }
extern "C" __declspec(dllexport) int GenesisTestOnly() { return 1; }
