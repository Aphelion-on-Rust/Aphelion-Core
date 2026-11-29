#!/usr/bin/env bash
# Builds the native ray tracer without CMake (g++/clang++ only). Output: ./build/
set -euo pipefail
cd "$(dirname "$0")"
mkdir -p build
CXX="${CXX:-g++}"
case "$(uname -s)" in
  Darwin*) LIB=libaphelion_rt.dylib; FLAGS="-dynamiclib" ;;
  MINGW*|MSYS*|CYGWIN*) LIB=aphelion_rt.dll; FLAGS="-shared" ;;
  *) LIB=libaphelion_rt.so; FLAGS="-shared -fPIC" ;;
esac
$CXX -std=c++17 -O3 -fvisibility=hidden $FLAGS aphelion_rt.cpp -o "build/$LIB" -pthread
$CXX -std=c++17 -O2 test_rt.cpp aphelion_rt.cpp -o build/aphelion_rt_test -pthread
echo "Built build/$LIB"
./build/aphelion_rt_test
