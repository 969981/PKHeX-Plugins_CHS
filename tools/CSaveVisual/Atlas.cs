using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using PKHeX.Core;
using PKHeX.Drawing.Misc;
using PKHeX.Drawing.PokeSprite;

var output=args[0]; Directory.CreateDirectory(output);
int sprites=0,icons=0;
void Save(Bitmap? bmp,string key,bool sprite=false){
 if(bmp is null)return;
 var path=Path.Combine(output,key+".png");
 Directory.CreateDirectory(Path.GetDirectoryName(path)!);
 // The source may be a shared resource. Dispose only the copied bitmap.
 using var copy=new Bitmap(bmp);
 copy.Save(path,ImageFormat.Png);
 if(sprite)sprites++;else icons++;
}
(EntityContext context, IPersonalTable table)[] games=[
 (EntityContext.Gen7b,PersonalTable.GG),(EntityContext.Gen8,PersonalTable.SWSH),
 (EntityContext.Gen8b,PersonalTable.BDSP),(EntityContext.Gen8a,PersonalTable.LA),
 (EntityContext.Gen9,PersonalTable.SV),(EntityContext.Gen9a,PersonalTable.ZA)];
foreach(var (context,table) in games){
 for(ushort sp=1;sp<=table.MaxSpeciesID;sp++){
  if(!table.IsSpeciesInGame(sp))continue;
  for(byte form=0;form<Math.Max(1,(int)table[sp].FormCount);form++){
   if(!table.IsPresentInGame(sp,form))continue;
   for(byte gender=0;gender<3;gender++){
    foreach(var shiny in new[]{Shiny.Never,Shiny.AlwaysStar,Shiny.AlwaysSquare}){
     for(uint arg=0;arg<(sp==869?7:1);arg++){
      Save(SpriteUtil.GetSprite(sp,form,gender,arg,0,false,shiny,context),$"sprite/{context}_{sp}_{form}_{gender}_{arg}_{shiny}",true);
     }
    }
   }
  }
 }
 Console.WriteLine($"{context}: {sprites} sprite PNGs cumulative");
}
for(byte t=0;t<20;t++)Save(TypeSpriteUtil.GetTypeSpriteIcon(t),$"type/{t}");
for(int b=0;b<=255;b++)Save(SpriteUtil.GetBallSprite((byte)b),$"ball/{b}");
for(int i=1;i<=3000;i++)Save(SpriteUtil.GetItemSpriteA(i)??SpriteUtil.GetItemSprite(i),$"item/{i}");
foreach(var r in Enum.GetValues<RibbonIndex>().Distinct())Save(RibbonSpriteUtil.GetRibbonSprite(r),$"ribbon/{(int)r}");
Console.WriteLine($"Sprite PNGs={sprites}; icons={icons}");
File.WriteAllText(Path.Combine(output,"atlas-manifest.txt"),$"Sprite PNGs={sprites}\nIcons={icons}\n");
