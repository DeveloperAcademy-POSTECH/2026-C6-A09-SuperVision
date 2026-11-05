using System;using System.IO;using System.Linq;using UnityEngine;using Newtonsoft.Json;using SuperVision.ReachData;using SuperVision.ExperimentalClimb;
namespace UnityEngine {public static class JsonUtility {public static T FromJson<T>(string s)=>JsonConvert.DeserializeObject<T>(s);}}
namespace SuperVision.ExperimentalClimb {public static class PersonalizedExperiment {public static void Status(string s){}}public class OrientedHoldContact {public Bounds LocalBounds;public Transform transform;public float Distance(Vector3 p)=>0;}}
class FieldsOnly:Newtonsoft.Json.Serialization.DefaultContractResolver {protected override System.Collections.Generic.IList<Newtonsoft.Json.Serialization.JsonProperty> CreateProperties(Type type,MemberSerialization memberSerialization){return base.CreateProperties(type,memberSerialization).Where(p=>type.GetField(p.PropertyName)!=null).ToList();}}
class GeneratedCourseHost {
 [System.Runtime.InteropServices.DllImport("GeneratedMappingAudit")]static extern int RC_PersonalizedValidateGenerated(string workspace,string request,int enabled,float[] correction);
 static int checks;static void Check(bool value,string why){checks++;if(!value)throw new Exception(why);}
 static void Main(string[] args) {
  string root=args[0];
  foreach(var fixture in new[]{"wide","narrow","asymmetric","insufficient"})foreach(bool upper in new[]{false,true}) {
   var input=ReachWorkspaceReader.ReadFile(root+"/DYNO unity/Assets/Resources/GeneratedWorkspaces/"+fixture+".json");
   var started=DateTime.UtcNow;
   try {
    var p=new PersonalizedCourse(input,int.Parse(Environment.GetEnvironmentVariable("DYNO_GENERATED_SEED")??"7"),new GeneratedCourseSettings{upper=upper});
    if(Environment.GetEnvironmentVariable("DYNO_NATIVE_AUDIT")=="1") {
     string workspace=File.ReadAllText(root+"/DYNO unity/Assets/Resources/GeneratedWorkspaces/"+fixture+".json");
     var fixedPositions=p.positions.ToArray();
     int corrections=GeneratedMappingValidation.Validate(p,(request,correction)=>{
      string json=JsonConvert.SerializeObject(request,new JsonSerializerSettings{ContractResolver=new FieldsOnly()});
      int baseline=RC_PersonalizedValidateGenerated(workspace,json,0,correction);
      return baseline==1?RC_PersonalizedValidateGenerated(workspace,json,1,correction):baseline;
     });
     Check(p.positions.SequenceEqual(fixedPositions),"Mapping corrections never move contacts");
     Console.WriteLine("Native mapping accepted corrections="+corrections+" maxGain="+p.MaximumAuditedGain+" amplifiedSteps="+p.AuditedAmplifiedSteps);
    }
    Console.WriteLine(fixture+" upper="+upper+" holds="+p.Count+" goal="+p.GoalHeight+" primary="+p.PrimaryRoute.Count+" alt="+p.AlternateRoute.Count+" ms="+(DateTime.UtcNow-started).TotalMilliseconds);
    Check(fixture!="insufficient","Insufficient must fail");
    var palmProbe=new PersonalizedCourse(input,p.Seed,new GeneratedCourseSettings{upper=upper});int probeHold=palmProbe.PrimaryRoute[0].Hold,probeHand=palmProbe.PrimaryRoute[0].Hand;
    palmProbe.ConstrainRealPull(probeHold,probeHand,0,new Vector3(2,-.1f,.4f));
    Check(palmProbe.PullLimitFor(probeHold)==0,"Real palm outside support freezes even if virtual contact is inside");
    palmProbe.ConstrainRealPull(probeHold,probeHand,0,palmProbe.positions[probeHold]);
    Check(palmProbe.PullLimitFor(probeHold)==0,"Re-grip cannot renew reduced support allowance");
    Check(Math.Abs(p.GoalHeight-(upper?10.584:5.292))<.001,"Exact length");
    foreach(var pair in p.Pairs)Check(Vector3.Dot((p.positions[pair.B]-p.positions[pair.A]).normalized,pair.UnitDirection)>.9999f,"A→B direction preserved");
    foreach(var route in new[]{p.PrimaryRoute,p.AlternateRoute}) {
     float height=0;int b=0;
     foreach(var step in route) {
      Check(step.DepartureHeight>=height,"Monotone departure");
      Check(step.DepartureHeight<=p.PullLimitFor(step.Hold)+.0001f,"Fixed endpoint");
      Check(p.RequiredChallenges[step.Hold]<=b,"B order");
      if(b<p.Pairs.Length&&p.Pairs[b].B==step.Hold)b++;
      int hand=step.Hand;var region=input.GetArm(hand==0?"left":"right").assumedRegion;
      for(float y=height;y<=step.DepartureHeight;y+=.003f){var pt=p.positions[step.Hold]-Vector3.up*y;pt.z=-pt.z;Check(AssumedReachRegionReader.Query(region,pt,input.frame.id).State=="assumedReachable","Supported actual pull hand="+hand+" hold="+step.Hold+" body="+y);}
      height=step.DepartureHeight;
     }
     Check(b==p.Pairs.Length&&Math.Abs(height-p.GoalHeight)<.001,"All B to goal");
    }
    File.WriteAllText(args[1]+"/"+fixture+(upper?"-long":"-short")+"-mapping.json",JsonConvert.SerializeObject(p.BuildMappingRequest(p.PrimaryRoute),new JsonSerializerSettings{ContractResolver=new FieldsOnly()}));
    File.WriteAllText(args[1]+"/"+fixture+(upper?"-long":"-short")+".json",JsonConvert.SerializeObject(new {schema="dyno-game-terrain-fixture/1",status="runtime_host_unfitted",seed=p.Seed,goalHeight=p.GoalHeight,holds=p.positions.Select((v,i)=>new {id=i,role=p.Roles[i],contact=new{x=v.x,y=v.y,z=v.z},rotation=new{x=0,y=0,z=0,w=1},localEndHeight=p.LocalEndHeights[i],maxMotorHeight=p.PullLimitFor(i),footprint=new{width=.13,height=.10,depth=.12}}),summit=new{minimumEdgeHeight=p.Bounds.max.y+.39f,twoHandEdgeWidth=.6},primary=p.PrimaryRoute,alternate=p.AlternateRoute,pairs=p.Pairs.Select(v=>new {v.A,v.B,v.ReferenceHeight,v.RecommendedHand,unitDirection=new{x=v.UnitDirection.x,y=v.UnitDirection.y,z=v.UnitDirection.z},v.Recovery})},Formatting.Indented));
   }catch(InvalidOperationException e) {Console.WriteLine(fixture+" upper="+upper+" FAILURE ms="+(DateTime.UtcNow-started).TotalMilliseconds+" "+e.Message);Check(fixture=="narrow"||fixture=="insufficient","Unexpected failure "+fixture);}
  }
  Console.WriteLine("GENERATED_COURSE_HOST_PASS checks="+checks);
 }
}
