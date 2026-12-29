
local p=app.params; local spr=app.open(p.src); local n=tonumber(p.n)
local sheet=Image{fromFile=p.sheet}; local cols=sheet.width//128
local dirs={"S","SW","W","NW","N","NE","E","SE"}; local layer=spr.layers[1]
local base=#spr.frames; local dur=n==3 and {0.18,0.05,0.22} or {0.1}
for k=0,8*n-1 do
  local f=base+k+1; spr:newEmptyFrame(f)
  local im=Image(128,128,ColorMode.RGB); im:drawImage(sheet,Point(-(k%cols)*128,-(k//cols)*128))
  if layer:cel(f) then spr:deleteCel(layer,f) end
  spr:newCel(layer,f,im,Point(0,0)); spr.frames[f].duration=dur[k%n+1]
end
for d=1,8 do local t=spr:newTag(base+(d-1)*n+1,base+d*n); t.name="attack_"..dirs[d]; t.color=Color{r=226,g=70,b=80} end
spr:saveAs(p.out)
