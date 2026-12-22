import { readFileSync, writeFileSync } from 'node:fs'
import { performance } from 'node:perf_hooks'
const bytes = readFileSync('frames.f32')
const frames = Array.from({length:bytes.length / 8192}, (_,i) =>
    new Float32Array(bytes.buffer, bytes.byteOffset + i*8192, 2048))
const answers = JSON.parse(readFileSync('answers.json','utf8'))
const x = new Float64Array(256)
function period(samples) {
    for (let i=0;i<256;i++) {
        let sum=0
        for (let j=0;j<8;j++) sum += samples[8*i+j]
        x[i]=sum
    }
    let left=0, mid=0, best=0, answer=0, positive=true
    for(let lag=1;lag<=222;lag++) {
        let ac=0, power=0
        for(let j=lag;j<256;j++) {
            const a=x[j], b=x[j-lag]
            ac+=a*b
            power+=a*a+b*b
        }
        const right=power>1e-10?2*ac/power:0
        if(right<=0) positive=false
        if(!positive && mid>=.90 && mid>left && mid>=right && mid>best) {
            if(answer===0) answer=lag-1+.5*(left-right)/(left-2*mid+right)
            best=mid
        }
        left=mid
        mid=right
    }
    return answer
}
const {instance} = await WebAssembly.instantiate(readFileSync('kernel.wasm'))
const wasm=instance.exports
wasm.memory.grow(1)
const ptr = wasm.__heap_base.value
const input = new Float32Array(wasm.memory.buffer, ptr, 2048)
function compiled(f) {
    input.set(f)
    return wasm.period(ptr,ptr+8192)
}
function measure(name, fn) {
    let checksum=0
    frames.forEach((f,i)=>{
        if(!(Math.abs(fn(f)-answers[i])<1e-7)) throw Error('Mismatch at '+i)
    })
    for(let i=0;i<3000;i++) checksum+=fn(frames[i%frames.length])
    const times=new Float64Array(frames.length*12)
    for(let i=0;i<times.length;i++) {
        const f=frames[i%frames.length]
        const start=performance.now()
        const answer=fn(f)
        const end=performance.now()
        checksum+=answer
        times[i]=(end-start)*1000
    }
    times.sort()
    const p=q=>Number(times[Math.ceil(times.length*q)-1].toFixed(2))
    const result={name,medianUs:p(.5),p95Us:p(.95),p99Us:p(.99),checksum}
    console.log(result)
    return result
}
writeFileSync('web.json',JSON.stringify([measure('JavaScript',period),measure('WebAssembly',compiled)],null,2))
