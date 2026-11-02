// Compile with clang++ -std=c++17 -pthread; exercises the production value cache.
#define REACH_PLANE_CACHE_TEST 1
#include "../DYNO unity/Assets/Plugins/Native/ReachUnityPlaneExtent.mm"
#include <cassert>
#include <thread>
#include <iostream>
int main() {
 ReachPlaneCache cache; auto epoch=cache.begin(); ReachPlaneValue out;
 const std::array<uint64_t,2> id{0x1020304050607080ULL,0x8070605040302010ULL};
 assert(!cache.read(id,out));
 { ReachPlaneValue input; input.width=2; input.height=3; input.matrix[0]=.5; input.matrix[12]=.25;
   cache.update(epoch,id,&input); input.width=999; }
 assert(cache.read(id,out)&&out.width==2&&out.height==3&&out.matrix[12]==.25);
 cache.update(epoch,id,nullptr); assert(!cache.read(id,out));
 auto next=cache.begin(); ReachPlaneValue old; old.width=7;
 cache.update(epoch,id,&old); assert(!cache.read(id,out));
 std::thread writer([&]{ for(int i=1;i<20000;i++) { ReachPlaneValue p; p.width=i;p.height=i*2;p.matrix[0]=i*3;cache.update(next,id,&p); } });
 for(int i=0;i<20000;i++) if(cache.read(id,out)) assert(out.height==out.width*2&&out.matrix[0]==out.width*3);
 writer.join();cache.begin();assert(!cache.read(id,out));
 std::cout<<"PASS owned copy, expired source, missing/removed IDs, generation reset/stale callback, atomic concurrent snapshots\n";
}
