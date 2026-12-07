#include "ExistingSpeakerListener.h"
#include <stdexcept>
#include <iostream>
int main(){int n=0;auto check=[&](bool b){if(!b)throw std::runtime_error("existing listener validation");n++;};ExistingSpeakerListener x;x.Validate();check(x.effective==0);x.requested=3;x.Validate();check(x.effective==0);x.requested=4;x.Validate();check(x.effective==0);x.poseResult=x.spatialResult=x.mainPoseResult=1;x.Validate();check(x.effective==4);x.spatialized=false;x.Validate();check(x.effective==4);x.poseResult=2;x.Validate();check(x.effective==0);x.poseResult=1;x.requested=0;x.Validate();check(x.effective==0);std::cout<<"Existing listener checks passed: "<<n<<"; no listener registration/mutation\n";}
