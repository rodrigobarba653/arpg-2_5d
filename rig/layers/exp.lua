local p=app.params; local spr=app.open(p.src); local old=spr.layers[1]
local names={} for s in p.names:gmatch("[^,]+") do names[#names+1]=s end  -- bottom to top
for _,n in ipairs(names) do
  local l=spr:newLayer(); l.name=n
  if n~="BG" then
    local sh=Image{fromFile=p.dir.."/"..n..".png"}
    for k=0,#spr.frames-1 do
      local im=Image(128,128,spr.colorMode); im:drawImage(sh,Point(-(k%20)*128,-(k//20)*128))
      if not im:isEmpty() then
        local b=im:shrinkBounds(); spr:newCel(l,k+1,Image(im,b),Point(b.x,b.y)) end
    end
  end
end
spr:deleteLayer(old); spr:saveAs(p.out)
