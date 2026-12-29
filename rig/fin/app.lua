local p=app.params; local spr=app.open(p.src); local n=5
local sheet=Image{fromFile=p.sheet}; local cols=sheet.width//128
local dirs={"S","SW","W","NW","N","NE","E","SE"}; local layer=spr.layers[1]; local base=#spr.frames
local function put(f,k)
  local im=Image(128,128,ColorMode.RGB); im:drawImage(sheet,Point(-(k%cols)*128,-(k//cols)*128))
  if layer:cel(f) then spr:deleteCel(layer,f) end
  spr:newCel(layer,f,im,Point(0,0))
end
for k=0,39 do spr:newEmptyFrame(base+k+1); put(base+k+1,k); spr.frames[base+k+1].duration=0.15 end
for d=1,8 do local t=spr:newTag(base+(d-1)*n+1,base+d*n); t.name="idle_"..dirs[d]; t.color=Color{r=170,g=170,b=180} end
-- getup ends on the first idle frame, so it must match the idle in this same file
for _,t in ipairs(spr.tags) do if t.name=="getup_W" then put(t.fromFrame.frameNumber+4,10) end end
-- appending frames stretches the last tag: put every tag back to its real length
local len={walk=6,run=6,attack=tonumber(p.atk),getup=5,idle=5}
for _,t in ipairs(spr.tags) do local k=t.name:match("^(%a+)_"); t.toFrame=spr.frames[t.fromFrame.frameNumber+len[k]-1] end
spr:saveAs(p.out)
