using System;
using UnityEngine;
using UnityEditor;
using SuperVision.ExperimentalClimb;
public static class ExperimentalClimbChecks
{
    sealed class Contacts:IClimbContacts
    {
        public int Count=>2;
        public float Height(int h)=>h;
        public float Distance(int h,Vector3 p)=>Vector3.Distance(p,new Vector3(h,0,0));
    }
    // A second provider proves the motor does not depend on PrototypeGripProvider.
    sealed class ReplacementGrip:IClimbGripProvider
    {
        public int Held(int hand)=>hand==0?1:-1;
        public ClimbRelease LastRelease(int hand)=>ClimbRelease.None;
        public void Step(int hand,ClimbHandFrame frame,ClimbMotion motion,IClimbContacts contacts){}
        public void Release(int hand,ClimbRelease cause){}
        public void Suspend(){}
    }
    static int checks;
    static void Check(bool condition,string name){if(!condition)throw new Exception(name);checks++;}
    static ClimbHandFrame Frame(float y,double time, int hold=0,bool tracked=true)=>new ClimbHandFrame{wrist=new Vector3(0,y,0),contact=new Vector3(hold,0,0),tracked=tracked,gripKnown=true,squeezed=true,sourceTime=time};
    public static void Run()
    {
        try
        {
            SeededClimbLayoutChecks.Verify();
            var settings=new ClimbPrototypeSettings{stableSeconds=0};var c=new Contacts();
            var motor=new VerticalClimbMotor(settings,new PrototypeGripProvider(settings),c,1,.1f);
            double t=1;float y=0;
            for(int n=0;n<8;n++){motor.Step(Frame(y,t),default,t);t+=.02;y-=.004f;}
            Check(motor.Height>.015f,"Slow physical pull produces rise");
            float height=motor.Height;motor.Step(Frame(y+.004f,t),default,t);
            Check(Mathf.Approximately(height,motor.Height),"Stationary hand stops rise");
            height=motor.Height;t+=.02;y-=.025f;motor.Step(Frame(y,t),default,t);
            Check(motor.Grips.Held(0)==-1 && motor.Grips.LastRelease(0)==ClimbRelease.FastPull && height==motor.Height,"Fast sample releases before reward");
            for(int n=0;n<4;n++){t+=.02;motor.Step(Frame(y,t),default,t);}
            Check(motor.Grips.Held(0)==-1,"No reacquire inside released surface");
            t+=.02;var outside=Frame(y,t);outside.contact=Vector3.up;motor.Step(outside,default,t);
            t+=.02;motor.Step(Frame(y,t),default,t);
            Check(motor.Grips.Held(0)==0,"Same hand can reacquire after leaving; no alternating gate");
            height=motor.Height;t+=.02;motor.Step(default,default,t);
            t+=.02;y-=.09f;motor.Step(Frame(y,t),default,t);
            Check(height==motor.Height && motor.Grips.Held(0)==-1,"Missing and recovery frame cannot teleport rise");
            motor.Suspend();t+=1;motor.Step(Frame(y-.4f,t),default,t);
            Check(height==motor.Height,"Pause resume uses a new baseline");
            // Long gaps and outliers are input discontinuities, never a fast-pull success.
            t+=.5;motor.Step(Frame(y-.45f,t),default,t);
            Check(height==motor.Height,"Sample gap produces zero rise");
            motor=new VerticalClimbMotor(settings,new PrototypeGripProvider(settings),c,1,.1f);t=1;y=0;
            for(int n=0;n<8;n++){motor.Step(Frame(y,t),Frame(y,t),t);y-=.004f;t+=.02;}
            Check(motor.Height>.015f && motor.Height<.03f,"Two simultaneous hands never double reward");
            height=motor.Height;
            motor.Step(Frame(y,t),Frame(y,t,1),t);
            Check(height==motor.Height && motor.Owner==1,"Higher hold wins without support-switch reward");
            for(int n=0;n<40&&!motor.Completed;n++){t+=.02;y-=.004f;motor.Step(Frame(y,t),Frame(y,t,1),t);}
            Check(motor.Completed && Mathf.Approximately(motor.Height,.1f),"Only held final hold plus target height completes");
            height=motor.Height;t+=.02;motor.Step(Frame(y-.05f,t),Frame(y-.05f,t,1),t);
            Check(height==motor.Height,"Completion freezes rise");
            var manualSettings=new ClimbPrototypeSettings{autoGrab=false,stableSeconds=0};
            motor=new VerticalClimbMotor(manualSettings,new PrototypeGripProvider(manualSettings),c,1,.1f);t=1;
            var relaxed=Frame(0,t);relaxed.squeezed=false;motor.Step(relaxed,default,t);t+=.02;relaxed.sourceTime=t;motor.Step(relaxed,default,t);
            Check(motor.Grips.Held(0)==-1,"Fist mode does not acquire with relaxed fingers");
            t+=.02;motor.Step(Frame(0,t),default,t);
            Check(motor.Grips.Held(0)==0,"Fist mode acquires squeezed input");
            t+=.02;relaxed.sourceTime=t;motor.Step(relaxed,default,t);
            Check(motor.Grips.Held(0)==-1 && motor.Grips.LastRelease(0)==ClimbRelease.Relaxed,"Relaxing releases fist grip");
            motor=new VerticalClimbMotor(settings,new ReplacementGrip(),c,1,.1f);t=1;y=0;
            for(int n=0;n<8;n++){motor.Step(Frame(y,t,1),default,t);t+=.02;y-=.004f;}
            Check(motor.Height>.015f,"Alternative grip provider works with unchanged motor");
            motor=new VerticalClimbMotor(settings,new PrototypeGripProvider(settings),c,1,.1f);t=1;y=0;
            for(int n=0;n<40;n++){motor.Step(Frame(y,t),default,t);t+=.02;y-=.004f;}
            Check(!motor.Completed && Mathf.Approximately(motor.Height,.1f),"Height alone without final hold is not completion");
            float beforeRepeat=motor.Height;motor.Step(Frame(y+.004f,t-.02),default,t-.02);
            Check(motor.Height==beforeRepeat,"Repeated sensor frame cannot earn another reward");
            Debug.Log("EXPERIMENTAL_CLIMB_CHECKS_PASSED checks="+checks);EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
