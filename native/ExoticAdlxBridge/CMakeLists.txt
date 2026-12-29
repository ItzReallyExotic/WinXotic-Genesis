cmake_minimum_required(VERSION 3.15)
project(ExoticAdlxBridge LANGUAGES C CXX)

if(NOT DEFINED ADLX_SDK_ROOT OR NOT EXISTS "${ADLX_SDK_ROOT}/SDK/Include/ADLX.h")
    message(FATAL_ERROR "Set ADLX_SDK_ROOT to the root of the official AMD ADLX repository.")
endif()

add_library(ExoticAdlxBridge SHARED
    ExoticAdlxBridge.cpp
    GamepadFocus.cpp
    "${ADLX_SDK_ROOT}/SDK/ADLXHelper/Windows/Cpp/ADLXHelper.cpp"
    "${ADLX_SDK_ROOT}/SDK/Platform/Windows/WinAPIs.cpp"
)

target_link_libraries(ExoticAdlxBridge PRIVATE gameinput)
target_include_directories(ExoticAdlxBridge PRIVATE "${ADLX_SDK_ROOT}")
target_compile_features(ExoticAdlxBridge PRIVATE cxx_std_17)
target_compile_definitions(ExoticAdlxBridge PRIVATE UNICODE _UNICODE WIN32_LEAN_AND_MEAN NOMINMAX)
set_target_properties(ExoticAdlxBridge PROPERTIES
    OUTPUT_NAME "ExoticAdlxBridge"
    MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>"
    RUNTIME_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/$<CONFIG>"
    LIBRARY_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/$<CONFIG>"
)
