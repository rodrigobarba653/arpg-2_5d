local p=app.params; local n=8; local s=Sprite(128,128,ColorMode.RGB)
for i=2,n do s:newEmptyFrame(i) end
local old=s.layers[1]
for nm in p.names:gmatch("[^,]+") do
  local l=s:newLayer(); l.name=nm; local sh=nm~="BG" and Image{fromFile=p.dir.."/"..nm..".png"}
  if sh then for k=0,n-1 do local im=Image(128,128,ColorMode.RGB); im:drawImage(sh,Point(-k*128,0))
    if not im:isEmpty() then local b=im:shrinkBounds(); s:newCel(l,k+1,Image(im,b),Point(b.x,b.y)) end end end
end
s:deleteLayer(old)
local D={"S","SW","W","NW","N","NE","E","SE"}
for k=1,n do s.frames[k].duration=0.4; local t=s:newTag(k,k); t.name="defend_"..D[k]; t.color=Color{r=170,g=110,b=220} end
s:saveAs(p.out)
