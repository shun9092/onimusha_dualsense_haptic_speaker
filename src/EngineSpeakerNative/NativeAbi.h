#pragma once
#include <windows.h>
#include <cstdint>
// Confirmed from the shipped GetSpeakerConfiguration prologue and epilogue.
using SpeakerConfigFn=uint32_t*(*)(uint32_t* result,uint64_t output);
inline uint32_t ReadSpeakerConfig(SpeakerConfigFn function,uint64_t id,bool& exception){
 uint32_t value=0;__try{function(&value,id);return value;}__except(EXCEPTION_EXECUTE_HANDLER){exception=true;return 0;}
}
