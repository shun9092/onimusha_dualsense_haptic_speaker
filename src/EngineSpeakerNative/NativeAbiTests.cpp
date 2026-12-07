#include "NativeAbi.h"
#include <iostream>
struct Config {uint32_t value;Config():value(0){}};
__declspec(noinline) Config NativeReturn(uint64_t id){Config value;value.value=id==42?0x3102u:0u;return value;}
int main(){bool exception=false;auto f=reinterpret_cast<SpeakerConfigFn>(&NativeReturn);if(ReadSpeakerConfig(f,42,exception)!=0x3102u||exception)return 1;if(ReadSpeakerConfig(f,0,exception)!=0||exception)return 2;std::cout<<"PASS: Win64 hidden return buffer, production adapter, output ID argument\n";return 0;}
