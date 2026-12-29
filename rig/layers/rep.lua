local p=app.params; local s=app.open(p.src); local sh=Image{fromFile=p.sheet}; local l=s.layers[1]
for k=0,39 do if k%5<4 then
  local im=Image(128,128,s.colorMode); im:drawImage(sh,Point(-(k%5)*128,-(k//5)*128))
  if l:cel(121+k) then s:deleteCel(l,121+k) end
  s:newCel(l,121+k,im,Point(0,0)) end end
s:saveAs(p.out)
