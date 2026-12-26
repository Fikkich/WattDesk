using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
partial class MeterEngine{
    static bool init=false;
    bool off=false;
    readonly TestProfile extra = new();
    static List<string> Query(string type,string field)=>throw new Exception("DXCore unavailable");
    [DllImport("nvml.dll")] static extern int nvmlInit_v2();
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint id,out IntPtr dev);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetPowerUsage(IntPtr dev,out uint power);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr dev,int sensor,out uint value);
    static void Main(string[] args){
        if (!ValidRecord("S20261226110000", new double[9]) || ValidRecord("Sbad",new double[9])
            || ValidRecord("T", new double[8]) || ValidRecord("Agame",null)
            || ValidRecord("T", [0,0,0,0,0,0,0,0,double.NaN])) throw new Exception("History validation");
        Console.WriteLine("History validation passed");
        new MeterEngine().TestTariff();
        var meter = new MeterEngine();
        meter.UpdateActivity(true, 123, 3, 0);
        meter.UpdateActivity(true, 0, 3, 3000);
        if (meter.workerPid != 123) throw new Exception("Short drop");
        meter.UpdateActivity(true, 0, 3, 11000);
        if (meter.workerPid != 0) throw new Exception("Idle");
        meter.UpdateActivity(true, 123, 3, 15000);
        meter.UpdateActivity(false, 123, 3, 16000);
        if (meter.workerPid != 0) throw new Exception("Input returned");
        if (WorkScore("game", 5, 85, 16) <= WorkScore("browser", 4, 3, 16)
            || WorkScore("render", 320, 0, 16) <= 0
            || WorkScore("game", 0, 0, 8) != 0
            || WorkScore("dwm", 12, 80, 8) != 0) throw new Exception("Activity detection");
        Console.WriteLine("GPU game, CPU render, idle and compositor passed");
        if (args.Contains("--live")) Console.WriteLine($"Busy PID: {BusyProcess()}");
        var ig=new Device("Intel Xe",true);
        var nv=new Device("NVIDIA RTX",false);
        var amd=new Device("AMD Radeon RX",false);
        var i=new Reading(ig.Name,9,45);
        var a=new Reading(nv.Name,72,66);
        var b=new Reading(nv.Name,130,72);
        var r=new Reading(amd.Name,45,58);
        void Check(string name,double expected,List<Device> devices,List<Reading> primary,List<Reading> helper,int additional=0){
            var cards=Resolve(devices,primary,helper,20);
            if(cards.Sum(c=>c.Watts)!=expected||cards.Length!=devices.Count+additional)throw new Exception(name);
            Console.WriteLine($"{name}: {expected} W");
        }
        Check("Integrated",0,[ig],[],[i]);
        Check("Hybrid",72,[ig,nv],[a],[a,i]);
        Check("Hybrid AMD",45,[new("AMD Radeon 780M",true),amd],[],[r,new("AMD Radeon 780M",11,56)]);
        Check("Intel Arc",130,[ig,new("Intel Arc A770",false)],[],[i,new("Intel Arc A770",130,65)]);
        Check("Identical models",202,[nv,nv],[a,b],[a,b]);
        Check("eGPU",202,[nv],[b with {Name="NVIDIA RTX eGPU"},a],[],1);
        Check("Mixed",117,[nv,amd],[a],[r,a]);
        Check("Sleeping GPU",0,[nv],[a with {Watts=0}],[a]);
        Check("Missing sensor",92,[nv,amd],[a],[]);
        Check("Fallback",72,[nv],[a with {Watts=-1}],[a]);
        for(int n=0;n<7;n++)if(ScreenPower(n,25)!=25*n)throw new Exception();
        if(ScreenPower(3,32)!=96)throw new Exception();
        Console.WriteLine("Screens 0..6 and custom watts passed");
        if(args.Contains("--live")){
            foreach(var device in Inventory())Console.WriteLine(device);
            var live=new MeterEngine();
            Console.WriteLine($"Displays: {live.Screens()} W");
            foreach(var x in live.ReadGraphics())Console.WriteLine(x);
        }
    }
}
