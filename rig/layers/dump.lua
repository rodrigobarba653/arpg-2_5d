local p=app.params; local s=app.open(p.src); local N=#s.frames
for i,l in ipairs(s.layers) do
  local o=Image(2560,128*math.ceil(N/20),s.colorMode)
  for _,c in ipairs(l.cels) do local k=c.frameNumber-1; o:drawImage(c.image,Point((k%20)*128+c.position.x,(k//20)*128+c.position.y)) end
  o:saveAs{filename=p.dir.."/chk_"..l.name..".png",palette=s.palettes[1]}
  print(l.name,#l.cels,l.isVisible,l.opacity)
end
