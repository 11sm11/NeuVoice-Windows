cmake_minimum_required(VERSION 3.20)
project(NeuVoiceSapi LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)

if(MSVC)
    set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded")
    add_compile_definitions(UNICODE _UNICODE NOMINMAX WIN32_LEAN_AND_MEAN)
endif()

add_library(neuvoice_sapi_core STATIC
    text_chunker.cpp
    config.cpp
    pcm_utils.cpp
)
target_include_directories(neuvoice_sapi_core PUBLIC ${CMAKE_CURRENT_SOURCE_DIR})

if(WIN32)
    add_library(NeuVoiceSapi SHARED
        dllmain.cpp
        sapi_engine.cpp
        neutts_loader.cpp
        NeuVoiceSapi.def
    )
    target_link_libraries(NeuVoiceSapi PRIVATE
        neuvoice_sapi_core
        ole32
        advapi32
        shell32
        uuid
    )
    target_include_directories(NeuVoiceSapi PRIVATE ${CMAKE_CURRENT_SOURCE_DIR}/../include)
endif()

add_executable(NeuVoiceSapiTests tests/test_main.cpp)
target_link_libraries(NeuVoiceSapiTests PRIVATE neuvoice_sapi_core)
