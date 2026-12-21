#include <Windows.h>
#include <cstdint>
#include "SDK/ADLXHelper/Windows/Cpp/ADLXHelper.h"
#include "SDK/Include/I3DSettings3.h"

using namespace adlx;

namespace
{
    constexpr int FEATURE_AFMF = 1;
    constexpr int FEATURE_RSR = 2;
    constexpr int FEATURE_RIS = 3;

    // Stable bridge errors; successful ADLX calls are normalized to zero.
    constexpr int BRIDGE_INVALID_FEATURE = -1001;
    constexpr int BRIDGE_INITIALIZE_FAILED = -1002;
    constexpr int BRIDGE_SERVICE_FAILED = -1003;
    constexpr int BRIDGE_FEATURE_INTERFACE_FAILED = -1004;
    constexpr int BRIDGE_UNSUPPORTED = -1005;
    constexpr int BRIDGE_STATE_FAILED = -1006;
    constexpr int BRIDGE_SET_FAILED = -1007;

    // The Ally uses its integrated Radeon GPU. Avoid changing another GPU on multi-GPU systems.
    IADLX3DImageSharpeningPtr GetIntegratedImageSharpening(IADLXSystem* system, IADLX3DSettingsServices* settings)
    {
        IADLXGPUListPtr gpus;
        if (!ADLX_SUCCEEDED(system->GetGPUs(&gpus)) || gpus == nullptr)
            return nullptr;

        for (adlx_uint index = 0; index < gpus->Size(); ++index)
        {
            IADLXGPUPtr gpu;
            ADLX_GPU_TYPE type = GPUTYPE_UNDEFINED;
            if (!ADLX_SUCCEEDED(gpus->At(index, &gpu)) || gpu == nullptr)
                continue;
            if (gpus->Size() > 1 && (!ADLX_SUCCEEDED(gpu->Type(&type)) || type != GPUTYPE_INTEGRATED))
                continue;

            IADLX3DImageSharpeningPtr ris;
            if (ADLX_SUCCEEDED(settings->GetImageSharpening(gpu, &ris)))
                return ris;
        }
        return nullptr;
    }

    int ReadFeatureState(ADLXHelper& helper, int feature, int* supported, int* enabled)
    {
        if (supported == nullptr || enabled == nullptr ||
            (feature != FEATURE_AFMF && feature != FEATURE_RSR && feature != FEATURE_RIS))
            return BRIDGE_INVALID_FEATURE;

        *supported = 0;
        *enabled = 0;

        int result = 0;
        {
            IADLX3DSettingsServicesPtr settings;
            IADLXSystem* system = helper.GetSystemServices();
            if (system == nullptr || !ADLX_SUCCEEDED(system->Get3DSettingsServices(&settings)))
            {
                result = BRIDGE_SERVICE_FAILED;
            }
            else if (feature == FEATURE_RIS)
            {
                auto ris = GetIntegratedImageSharpening(system, settings);
                adlx_bool isSupported = false;
                adlx_bool isEnabled = false;
                if (ris == nullptr)
                    result = BRIDGE_FEATURE_INTERFACE_FAILED;
                else if (!ADLX_SUCCEEDED(ris->IsSupported(&isSupported)))
                    result = BRIDGE_STATE_FAILED;
                else if (isSupported && !ADLX_SUCCEEDED(ris->IsEnabled(&isEnabled)))
                    result = BRIDGE_STATE_FAILED;

                *supported = isSupported ? 1 : 0;
                *enabled = isEnabled ? 1 : 0;
            }
            else if (feature == FEATURE_RSR)
            {
                IADLX3DRadeonSuperResolutionPtr rsr;
                if (!ADLX_SUCCEEDED(settings->GetRadeonSuperResolution(&rsr)) || rsr == nullptr)
                {
                    result = BRIDGE_FEATURE_INTERFACE_FAILED;
                }
                else
                {
                    adlx_bool isSupported = false;
                    if (!ADLX_SUCCEEDED(rsr->IsSupported(&isSupported)))
                        result = BRIDGE_STATE_FAILED;
                    else
                    {
                        *supported = isSupported ? 1 : 0;
                        if (isSupported)
                        {
                            adlx_bool isEnabled = false;
                            if (!ADLX_SUCCEEDED(rsr->IsEnabled(&isEnabled)))
                                result = BRIDGE_STATE_FAILED;
                            else
                                *enabled = isEnabled ? 1 : 0;
                        }
                    }
                }
            }
            else
            {
                IADLX3DSettingsServices1Ptr settings1(settings);
                if (settings1 == nullptr)
                {
                    result = BRIDGE_FEATURE_INTERFACE_FAILED;
                }
                else
                {
                    IADLX3DAMDFluidMotionFramesPtr afmf;
                    if (!ADLX_SUCCEEDED(settings1->GetAMDFluidMotionFrames(&afmf)) || afmf == nullptr)
                    {
                        result = BRIDGE_FEATURE_INTERFACE_FAILED;
                    }
                    else
                    {
                        adlx_bool isSupported = false;
                        if (!ADLX_SUCCEEDED(afmf->IsSupported(&isSupported)))
                            result = BRIDGE_STATE_FAILED;
                        else
                        {
                            *supported = isSupported ? 1 : 0;
                            if (isSupported)
                            {
                                adlx_bool isEnabled = false;
                                if (!ADLX_SUCCEEDED(afmf->IsEnabled(&isEnabled)))
                                    result = BRIDGE_STATE_FAILED;
                                else
                                    *enabled = isEnabled ? 1 : 0;
                            }
                        }
                    }
                }
            }
        } // Release every ADLX interface before terminating ADLX.

        return result;
    }

    int WriteFeatureState(ADLXHelper& helper, int feature, int enabled)
    {
        if (feature != FEATURE_AFMF && feature != FEATURE_RSR && feature != FEATURE_RIS)
            return BRIDGE_INVALID_FEATURE;

        int result = 0;
        {
            IADLX3DSettingsServicesPtr settings;
            IADLXSystem* system = helper.GetSystemServices();
            if (system == nullptr || !ADLX_SUCCEEDED(system->Get3DSettingsServices(&settings)))
            {
                result = BRIDGE_SERVICE_FAILED;
            }
            else if (feature == FEATURE_RIS)
            {
                auto ris = GetIntegratedImageSharpening(system, settings);
                adlx_bool isSupported = false;
                if (ris == nullptr)
                    result = BRIDGE_FEATURE_INTERFACE_FAILED;
                else if (!ADLX_SUCCEEDED(ris->IsSupported(&isSupported)))
                    result = BRIDGE_STATE_FAILED;
                else if (!isSupported)
                    result = BRIDGE_UNSUPPORTED;
                else if (!ADLX_SUCCEEDED(ris->SetEnabled(enabled != 0)))
                    result = BRIDGE_SET_FAILED;
            }
            else if (feature == FEATURE_RSR)
            {
                IADLX3DRadeonSuperResolutionPtr rsr;
                if (!ADLX_SUCCEEDED(settings->GetRadeonSuperResolution(&rsr)) || rsr == nullptr)
                {
                    result = BRIDGE_FEATURE_INTERFACE_FAILED;
                }
                else
                {
                    adlx_bool isSupported = false;
                    if (!ADLX_SUCCEEDED(rsr->IsSupported(&isSupported)))
                        result = BRIDGE_STATE_FAILED;
                    else if (!isSupported)
                        result = BRIDGE_UNSUPPORTED;
                    else if (!ADLX_SUCCEEDED(rsr->SetEnabled(enabled != 0)))
                        result = BRIDGE_SET_FAILED;
                }
            }
            else
            {
                IADLX3DSettingsServices1Ptr settings1(settings);
                if (settings1 == nullptr)
                {
                    result = BRIDGE_FEATURE_INTERFACE_FAILED;
                }
                else
                {
                    IADLX3DAMDFluidMotionFramesPtr afmf;
                    if (!ADLX_SUCCEEDED(settings1->GetAMDFluidMotionFrames(&afmf)) || afmf == nullptr)
                    {
                        result = BRIDGE_FEATURE_INTERFACE_FAILED;
                    }
                    else
                    {
                        adlx_bool isSupported = false;
                        if (!ADLX_SUCCEEDED(afmf->IsSupported(&isSupported)))
                            result = BRIDGE_STATE_FAILED;
                        else if (!isSupported)
                            result = BRIDGE_UNSUPPORTED;
                        else if (!ADLX_SUCCEEDED(afmf->SetEnabled(enabled != 0)))
                            result = BRIDGE_SET_FAILED;
                    }
                }
            }
        } // Release every ADLX interface before terminating ADLX.

        return result;
    }
}

extern "C" __declspec(dllexport) int __cdecl ExoticAdlxGetFeatureState(int feature, int* supported, int* enabled)
{
    ADLXHelper helper;
    if (!ADLX_SUCCEEDED(helper.Initialize())) return BRIDGE_INITIALIZE_FAILED;
    return ReadFeatureState(helper, feature, supported, enabled);
}

extern "C" __declspec(dllexport) int __cdecl ExoticAdlxSetFeatureState(int feature, int enabled)
{
    ADLXHelper helper;
    if (!ADLX_SUCCEEDED(helper.Initialize())) return BRIDGE_INITIALIZE_FAILED;
    return WriteFeatureState(helper, feature, enabled);
}

// One initialization and one RAII termination per worker. All smart pointers
// are released inside the read/write helpers before the SDK is unloaded.
// feature 0 snapshots all controls. Other requests change one and read it back.
extern "C" __declspec(dllexport) int __cdecl ExoticAdlxTransaction(int feature, int target)
{
    if (feature < 0 || feature > FEATURE_RIS || target < 0 || target > 2) return 2;
    ADLXHelper helper;
    if (!ADLX_SUCCEEDED(helper.Initialize())) return 6;
    int result = 0x5200;
    for (int id = FEATURE_AFMF; id <= FEATURE_RIS; ++id)
    {
        if (feature && feature != id) continue;
        int supported = 0, enabled = 0;
        int status = ReadFeatureState(helper, id, &supported, &enabled);
        if (feature)
        {
            if (status != 0 || !supported) return 3;
            int desired = target == 2 ? !enabled : target;
            if (desired != enabled && WriteFeatureState(helper, id, desired) != 0) return 4;
            if (ReadFeatureState(helper, id, &supported, &enabled) != 0 || !supported || enabled != desired) return 5;
        }
        int state = status == BRIDGE_FEATURE_INTERFACE_FAILED ? 1 :
            status != 0 ? 0 : !supported ? 1 : enabled ? 3 : 2;
        result |= state << ((id - 1) * 2);
    }
    return result;
}