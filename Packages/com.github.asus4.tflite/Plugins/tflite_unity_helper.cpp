// Adapted from the package's Android error reporter helper.
// Allocate for the complete formatted message; the original fixed buffer used vsprintf.
#include <cstdarg>
#include <cstdio>
#include <cstdlib>

extern "C" const char* UnityTFLiteStringFormat(const char* format, va_list original)
{
    if (!format) format = "TensorFlow Lite reported an unspecified error";
    va_list count;
    va_copy(count, original);
    const int length = std::vsnprintf(nullptr, 0, format, count);
    va_end(count);
    if (length < 0) return nullptr;
    char* message = static_cast<char*>(std::malloc(static_cast<size_t>(length) + 1));
    if (!message) return nullptr;
    va_list write;
    va_copy(write, original);
    std::vsnprintf(message, static_cast<size_t>(length) + 1, format, write);
    va_end(write);
    // IL2CPP marshals and frees the returned C string.
    return message;
}
