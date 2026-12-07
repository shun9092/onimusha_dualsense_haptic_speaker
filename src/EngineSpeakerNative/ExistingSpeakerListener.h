#pragma once
#include <cstdint>
struct ExistingSpeakerListener {
 uint64_t requested=0,effective=0;int poseResult=0,spatialResult=0,mainPoseResult=0;bool spatialized=true;uint32_t channelConfig=0;
 const char* Validate(){effective=0;if(!requested)return "unfiltered";if(requested!=4)return "unsupported_listener_rejected";if(mainPoseResult!=1||poseResult!=1||spatialResult!=1)return "listener_not_ready_fallback";effective=4;return "existing_registered_listener_selected";}
};
