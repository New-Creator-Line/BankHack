<script setup lang="ts">
import { computed, ref } from 'vue'

const props = withDefaults(
  defineProps<{
    src: string
    alt?: string
    zoom?: number
    lensSize?: number
  }>(),
  {
    alt: '',
    zoom: 1.85,
    lensSize: 112,
  },
)

const wrapRef = ref<HTMLElement | null>(null)
const active = ref(false)
const mx = ref(0)
const my = ref(0)

function updatePos(e: MouseEvent) {
  const el = wrapRef.value
  if (!el) return
  const rect = el.getBoundingClientRect()
  if (!rect.width || !rect.height) return

  const scaleX = rect.width / (el.offsetWidth || rect.width)
  const scaleY = rect.height / (el.offsetHeight || rect.height)
  mx.value = Math.max(0, Math.min(el.offsetWidth, (e.clientX - rect.left) / scaleX))
  my.value = Math.max(0, Math.min(el.offsetHeight, (e.clientY - rect.top) / scaleY))
}

function onEnter(e: MouseEvent) {
  updatePos(e)
  active.value = true
}

function onMove(e: MouseEvent) {
  if (!active.value) active.value = true
  updatePos(e)
}

function onLeave() {
  active.value = false
}

const radius = computed(() => props.lensSize / 2)

const maskStyle = computed(() => {
  const grad = `radial-gradient(circle ${radius.value}px at ${mx.value}px ${my.value}px, #000 0%, #000 90%, transparent 100%)`
  return {
    maskImage: grad,
    WebkitMaskImage: grad,
    opacity: active.value ? 1 : 0,
  }
})

const zoomedImgStyle = computed(() => ({
  transformOrigin: `${mx.value}px ${my.value}px`,
  transform: `scale(${props.zoom})`,
}))

const ringStyle = computed(() => ({
  width: `${props.lensSize}px`,
  height: `${props.lensSize}px`,
  left: `${mx.value - radius.value}px`,
  top: `${my.value - radius.value}px`,
  opacity: active.value ? 1 : 0,
}))
</script>

<template>
  <div
    ref="wrapRef"
    class="sl-phone-lens relative w-full overflow-hidden rounded-[17px] cursor-zoom-in"
    @mouseenter="onEnter"
    @mousemove="onMove"
    @mouseleave="onLeave"
  >
    <img
      :src="src"
      :alt="alt"
      class="block w-full h-auto rounded-[17px] object-contain select-none pointer-events-none"
      draggable="false"
    />
    <div
      class="sl-lens-layer pointer-events-none absolute inset-0 rounded-[17px] overflow-hidden"
      :style="maskStyle"
    >
      <img
        :src="src"
        alt=""
        aria-hidden="true"
        class="block w-full h-auto rounded-[17px] object-contain select-none pointer-events-none"
        :style="zoomedImgStyle"
        draggable="false"
      />
    </div>
    <div
      class="sl-lens-ring pointer-events-none absolute rounded-full"
      :style="ringStyle"
    />
  </div>
</template>

<style scoped>
.sl-lens-layer,
.sl-lens-ring {
  transition: opacity 0.16s ease;
}

.sl-lens-ring {
  border: 1.5px solid rgba(33, 160, 56, 0.85);
  box-shadow:
    0 6px 18px rgba(15, 23, 42, 0.18),
    inset 0 0 0 1px rgba(255, 255, 255, 0.55);
}
</style>
