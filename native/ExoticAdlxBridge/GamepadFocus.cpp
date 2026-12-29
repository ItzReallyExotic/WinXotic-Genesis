#include <windows.h>
#include <GameInput.h>

// In-box Windows SDK GameInput ABI. Windows owns foreground transitions and
// releases the policy when the client dies. Never alter other apps or drivers.
extern "C" __declspec(dllexport) HRESULT __cdecl WinXoticGamepadFocus(bool enable)
{
    static IGameInput* input = nullptr; // UI thread only
    if (enable && !input)
    {
        HRESULT hr = GameInputCreate(&input);
        if (FAILED(hr)) return hr;
        input->SetFocusPolicy(GameInputExclusiveForegroundInput);
    }
    else if (!enable && input)
    {
        input->SetFocusPolicy(GameInputDefaultFocusPolicy);
        input->Release();
        input = nullptr;
    }
    return S_OK;
}
