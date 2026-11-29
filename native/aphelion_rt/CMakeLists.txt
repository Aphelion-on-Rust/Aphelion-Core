cmake_minimum_required(VERSION 3.16)
project(aphelion_rt VERSION 0.0.1 LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
if(NOT CMAKE_BUILD_TYPE)
  set(CMAKE_BUILD_TYPE Release)
endif()
set(CMAKE_CXX_VISIBILITY_PRESET hidden)
set(CMAKE_POSITION_INDEPENDENT_CODE ON)

add_library(aphelion_rt SHARED aphelion_rt.cpp aphelion_rt.h)
find_package(Threads REQUIRED)
target_link_libraries(aphelion_rt PRIVATE Threads::Threads)
target_include_directories(aphelion_rt PUBLIC ${CMAKE_CURRENT_SOURCE_DIR})

add_executable(aphelion_rt_test test_rt.cpp)
target_link_libraries(aphelion_rt_test PRIVATE aphelion_rt)

enable_testing()
add_test(NAME aphelion_rt_test COMMAND aphelion_rt_test)
