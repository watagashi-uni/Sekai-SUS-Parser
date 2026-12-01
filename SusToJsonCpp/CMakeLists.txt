cmake_minimum_required(VERSION 3.16)

project(SusToJsonCpp LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

add_library(sus_to_json_core
    src/SusToJson.cpp
)

target_include_directories(sus_to_json_core
    PUBLIC
        ${CMAKE_CURRENT_SOURCE_DIR}/include
)

add_executable(sus_to_json
    src/main.cpp
)

target_link_libraries(sus_to_json PRIVATE sus_to_json_core)

include(CTest)
if(BUILD_TESTING AND NOT EMSCRIPTEN)
    add_executable(sus_corpus_driver ../tests/CorpusDriver.cpp)
    target_include_directories(sus_corpus_driver PRIVATE src)
    target_link_libraries(sus_corpus_driver PRIVATE sus_to_json_core)
    add_executable(sus_to_json_tests
        tests/SusToJsonTests.cpp
    )
    target_link_libraries(sus_to_json_tests PRIVATE sus_to_json_core)
    add_test(NAME sus_to_json_tests COMMAND sus_to_json_tests)
    find_package(Python3 COMPONENTS Interpreter QUIET)
    if(Python3_Interpreter_FOUND)
        add_test(NAME ipa_compatibility_cases
            COMMAND ${Python3_EXECUTABLE} ${CMAKE_CURRENT_SOURCE_DIR}/../tests/check_ipa_cases.py
                --cpp $<TARGET_FILE:sus_corpus_driver>)
    endif()
endif()

if(EMSCRIPTEN)
    # The ABI converts parser exceptions into JSON errors / a -1 combo count.
    # Emscripten otherwise removes catch blocks in optimized builds.
    target_compile_options(sus_to_json_core PRIVATE -fexceptions)
    add_executable(sus_to_json_wasm
        src/wasm.cpp
    )
    target_link_libraries(sus_to_json_wasm PRIVATE sus_to_json_core)
    target_compile_options(sus_to_json_wasm PRIVATE -fexceptions)
    target_link_options(sus_to_json_wasm PRIVATE
        "-fexceptions"
        "SHELL:-s MODULARIZE=1"
        "SHELL:-s EXPORT_ES6=1"
        "SHELL:-s ENVIRONMENT=web"
        "SHELL:-s EXPORT_NAME=SusToJsonModule"
        "SHELL:-s ALLOW_MEMORY_GROWTH=1"
        "SHELL:-s STACK_SIZE=2MB"
        "SHELL:-s EXPORTED_FUNCTIONS=['_sus_to_json','_sus_combo_count','_sus_free','_malloc','_free']"
        "SHELL:-s EXPORTED_RUNTIME_METHODS=['ccall','cwrap','UTF8ToString','stringToNewUTF8']"
    )
endif()
