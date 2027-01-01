set -eu
fetch() {
 mkdir -p "$3"
 curl -fsSL --retry 3 "https://codeload.github.com/$1/tar.gz/$2" -o "$3.tar.gz"
 tar xzf "$3.tar.gz" -C "$3" --strip-components=1
}
base=CTranslate2-4.6.1/third_party
fetch OpenNMT/CTranslate2 refs/tags/v4.6.1 CTranslate2-4.6.1
fetch google/sentencepiece refs/tags/v0.2.1 sentencepiece-0.2.1
fetch google/cpu_features 8a494eb1e158ec2050e5f699a504fbc9b896a43b "$base/cpu_features" &
fetch gabime/spdlog 76fb40d95455f249bd70824ecfcae7a8f0930fa3 "$base/spdlog" &
fetch google/ruy 363f252289fb7a1fba1703d99196524698cb884d "$base/ruy"
wait
fetch pytorch/cpuinfo 082deffc80ce517f81dc2f3aebe6ba671fcd09c9 "$base/ruy/third_party/cpuinfo"
# Android bionic does not expose pthread_setaffinity_np. Default CT2 affinity is off.
sed -i 's/^#if !defined(__linux__) || defined(_OPENMP)$/#if defined(__ANDROID__) || !defined(__linux__) || defined(_OPENMP)/' CTranslate2-4.6.1/src/thread_pool.cc
