import http from 'node:http'
const boxes = new Map()
function clean(){
  for (const [id,b] of boxes) {
    b.queue = b.queue.filter(item=>item.until>Date.now())
    if (!b.busy && !b.wait && !b.queue.length) boxes.delete(id)
  }
}
setInterval(clean,30000).unref()
http.createServer(async(req,res)=>{
  const end=(status,data)=>res.writeHead(status,{'Cache-Control':'no-store'}).end(data)
  const id=req.url
  if(!/^\/[A-F0-9]{64}$/.test(id)) return end(404)
  if(!boxes.has(id)&&boxes.size>=512)return end(503)
  const b=boxes.get(id)??{queue:[]}
  boxes.set(id,b)
  if(req.method==='GET'){
    b.queue=b.queue.filter(x=>x.until>Date.now())
    if(b.queue.length)return end(200,b.queue.shift().data)
    if(b.wait)return end(409)
    const timer=setTimeout(()=>{b.wait=null;end(204)},22000)
    const send=data=>{clearTimeout(timer);b.wait=null;end(200,data)}
    b.wait=send
    res.on('close',()=>{clearTimeout(timer);if(b.wait===send)b.wait=null})
  }else if(req.method==='POST'){
    const size=Number(req.headers['content-length'])
    if(!(size>=64&&size<=4096))return end(413)
    b.busy=(b.busy||0)+1
    try{
      const chunks=[]
      for await(const part of req)chunks.push(part)
      const data=Buffer.concat(chunks)
      if(b.wait)b.wait(data)
      else if(b.queue.length>=16)return end(429)
      else b.queue.push({data,until:Date.now()+300000})
      end(202)
    }catch{res.destroy()}finally{b.busy--}
  }else end(405)
}).listen(Number(process.env.PORT||8788),'127.0.0.1')
