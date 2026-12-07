#!/bin/sh

script_dir=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd) || exit 1
repo_dir=$(CDPATH= cd -- "$script_dir/../.." && pwd) || exit 1

LD_LIBRARY_PATH="$repo_dir/.local/fna/lib64${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
        FNA3D_FORCE_DRIVER=OpenGL exec dotnet run --project "$script_dir/StarBreaker.csproj"
