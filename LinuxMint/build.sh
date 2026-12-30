#!/bin/sh
set -eu
cd "$(dirname "$0")"
# Linux Mint x64. .NET 10 SDK, python3, dpkg and the runtime dependencies listed in package.py.
if [ -e release ] || [ -e saaross-pdf_1.1.0-1_amd64.deb ]; then
    echo "Bitte einen frischen Quellcode-Ordner verwenden. / Use a fresh source directory."
    exit 1
fi
dotnet restore src/SaarMint.csproj --locked-mode
printf '%s  %s\n' d38b265d04aad78776aca84bca9a8fd29ea31a4befc05695de823928ecda010c "${NUGET_PACKAGES:-$HOME/.nuget/packages}/pdfsharp/6.2.2/pdfsharp.6.2.2.nupkg" | sha256sum -c -
dotnet publish src/SaarMint.csproj --no-restore -c Release -r linux-x64 --self-contained true -o release
./release/saaross-pdf --test
python3 package.py
dpkg-deb --info saaross-pdf_1.1.0-1_amd64.deb
sha256sum saaross-pdf_1.1.0-1_amd64.deb
