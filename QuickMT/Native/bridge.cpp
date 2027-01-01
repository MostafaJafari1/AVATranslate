#include <ctranslate2/translator.h>
#include <sentencepiece_processor.h>
#include <algorithm>
#include <cstdio>
#include <stdexcept>
#include <string>
#include <vector>

// The C# side serializes access and owns the handle. Native exceptions must
// never cross the C ABI, including failures during model initialization.
namespace {
struct Engine {
  sentencepiece::SentencePieceProcessor source, target;
  ctranslate2::Translator translator;
  explicit Engine(const std::string& path)
      : translator(path, ctranslate2::Device::CPU, ctranslate2::ComputeType::INT8,
                   {0}, false, {3}) {
    if (!source.Load(path + "/src.spm.model").ok() ||
        !target.Load(path + "/tgt.spm.model").ok())
      throw std::runtime_error("Cannot load SentencePiece");
  }

  std::string translate(const char* input) {
    std::vector<std::string> tokens;
    if (!source.Encode(input, &tokens).ok() || tokens.empty())
      throw std::runtime_error("Empty source tokens");
    ctranslate2::TranslationOptions opts;
    opts.beam_size = 3;
    opts.max_input_length = 0;
    opts.max_decoding_length = std::clamp<size_t>(tokens.size() * 3 + 16, 48, 384);
    auto result = translator.translate_batch({tokens}, opts);
    std::string text;
    if (result.empty() || !target.Decode(result.front().output(), &text).ok() || text.empty())
      throw std::runtime_error("Empty translation");
    return text;
  }
};
}
#define API extern "C" __attribute__((visibility("default")))
API void* ava_open(const char* path, char* error, int size) noexcept {
  try { return new Engine(path); }
  catch (const std::exception& e) { std::snprintf(error, size, "%s", e.what()); }
  catch (...) { std::snprintf(error, size, "Initialization failed"); }
  return nullptr;
}
API int ava_translate(void* handle, const char* text, char* buffer, int size) noexcept {
  try {
    const auto value = static_cast<Engine*>(handle)->translate(text);
    if (value.size() >= static_cast<size_t>(size)) throw std::runtime_error("Translation too long");
    std::snprintf(buffer, size, "%s", value.c_str());
    return 0;
  }
  catch (const std::exception& e) { std::snprintf(buffer, size, "%s", e.what()); }
  catch (...) { std::snprintf(buffer, size, "Inference failed"); }
  return -1;
}
API void ava_close(void* handle) noexcept { delete static_cast<Engine*>(handle); }
