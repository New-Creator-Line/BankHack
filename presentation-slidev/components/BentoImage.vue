<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useNav } from '@slidev/client'

const props = withDefaults(
  defineProps<{
    id: string
    src: string
    alt?: string
    maxHeight?: string
    imgClass?: string
    roundedClass?: string
    scale?: number
    offsetX?: number
    offsetY?: number
    cropTop?: number
    cropRight?: number
    cropBottom?: number
    cropLeft?: number
  }>(),
  {
    alt: '',
    maxHeight: undefined,
    imgClass: '',
    roundedClass: '',
    scale: 1,
    offsetX: 0,
    offsetY: 0,
    cropTop: 0,
    cropRight: 0,
    cropBottom: 0,
    cropLeft: 0,
  },
)

const isDev = import.meta.env.DEV
const { isPrintMode } = useNav()
const isEditorEnabled = computed(() => isDev && !isPrintMode.value)

const storageKey = computed(() => `bento-img:${props.id}`)

const scaleVal = ref(props.scale)
const offsetXVal = ref(props.offsetX)
const offsetYVal = ref(props.offsetY)
const cropTopVal = ref(props.cropTop)
const cropRightVal = ref(props.cropRight)
const cropBottomVal = ref(props.cropBottom)
const cropLeftVal = ref(props.cropLeft)

const isOpen = ref(false)
const copied = ref(false)
const containerRef = ref<HTMLElement | null>(null)
const popoverPos = ref({ top: 120, left: 120 })

let dragStartX = 0
let dragStartY = 0
let startOffsetX = 0
let startOffsetY = 0
let isDragging = false
let didDrag = false
let suppressSave = false

const loadFromStorage = () => {
  if (!isDev || typeof window === 'undefined') return
  try {
    const raw = window.localStorage.getItem(storageKey.value)
    if (!raw) return
    const parsed = JSON.parse(raw) as Record<string, unknown>
    suppressSave = true
    if (typeof parsed.scale === 'number') scaleVal.value = parsed.scale
    if (typeof parsed.offsetX === 'number') offsetXVal.value = parsed.offsetX
    if (typeof parsed.offsetY === 'number') offsetYVal.value = parsed.offsetY
    if (typeof parsed.cropTop === 'number') cropTopVal.value = parsed.cropTop
    if (typeof parsed.cropRight === 'number') cropRightVal.value = parsed.cropRight
    if (typeof parsed.cropBottom === 'number') cropBottomVal.value = parsed.cropBottom
    if (typeof parsed.cropLeft === 'number') cropLeftVal.value = parsed.cropLeft
  }
  catch {
    // Ignore malformed localStorage state in dev mode
  }
  finally {
    suppressSave = false
  }
}

const saveToStorage = () => {
  if (!isEditorEnabled.value || suppressSave || typeof window === 'undefined') return
  try {
    window.localStorage.setItem(
      storageKey.value,
      JSON.stringify({
        scale: Number(scaleVal.value.toFixed(2)),
        offsetX: Math.round(offsetXVal.value),
        offsetY: Math.round(offsetYVal.value),
        cropTop: Math.round(cropTopVal.value),
        cropRight: Math.round(cropRightVal.value),
        cropBottom: Math.round(cropBottomVal.value),
        cropLeft: Math.round(cropLeftVal.value),
      }),
    )
  }
  catch {
    // Ignore storage quota errors
  }
}

watch(
  [scaleVal, offsetXVal, offsetYVal, cropTopVal, cropRightVal, cropBottomVal, cropLeftVal],
  saveToStorage,
)

const updatePopoverPosition = () => {
  if (typeof window === 'undefined' || !containerRef.value) return
  const rect = containerRef.value.getBoundingClientRect()
  const popW = 280
  const popH = 320
  const margin = 12

  let left = rect.right + 10
  if (left + popW > window.innerWidth - margin) {
    left = rect.left - popW - 10
  }
  if (left < margin) {
    left = Math.min(Math.max(margin, rect.left), window.innerWidth - popW - margin)
  }

  let top = rect.top
  if (top + popH > window.innerHeight - margin) {
    top = window.innerHeight - popH - margin
  }
  if (top < margin) {
    top = margin
  }

  popoverPos.value = { top: Math.round(top), left: Math.round(left) }
}

const openEditor = () => {
  if (!isEditorEnabled.value) return
  updatePopoverPosition()
  isOpen.value = true
}

const closeEditor = () => {
  isOpen.value = false
}

const onToggleEditor = () => {
  if (!isEditorEnabled.value) return
  if (didDrag) {
    didDrag = false
    return
  }
  if (isOpen.value) {
    closeEditor()
  }
  else {
    openEditor()
  }
}

const onWindowPointerMove = (e: PointerEvent) => {
  if (!isDragging) return
  const dx = e.clientX - dragStartX
  const dy = e.clientY - dragStartY
  if (Math.abs(dx) > 2 || Math.abs(dy) > 2) {
    didDrag = true
  }
  offsetXVal.value = Math.round(startOffsetX + dx)
  offsetYVal.value = Math.round(startOffsetY + dy)
}

const stopDragListeners = () => {
  isDragging = false
  if (typeof window !== 'undefined') {
    window.removeEventListener('pointermove', onWindowPointerMove)
    window.removeEventListener('pointerup', stopDragListeners)
    window.removeEventListener('pointercancel', stopDragListeners)
  }
}

const onPointerDown = (e: PointerEvent) => {
  if (!isEditorEnabled.value) return
  didDrag = false
  if (!isOpen.value || e.button !== 0) return

  isDragging = true
  dragStartX = e.clientX
  dragStartY = e.clientY
  startOffsetX = offsetXVal.value
  startOffsetY = offsetYVal.value

  window.addEventListener('pointermove', onWindowPointerMove)
  window.addEventListener('pointerup', stopDragListeners)
  window.addEventListener('pointercancel', stopDragListeners)
}

const onReset = () => {
  suppressSave = true
  scaleVal.value = props.scale
  offsetXVal.value = props.offsetX
  offsetYVal.value = props.offsetY
  cropTopVal.value = props.cropTop
  cropRightVal.value = props.cropRight
  cropBottomVal.value = props.cropBottom
  cropLeftVal.value = props.cropLeft
  suppressSave = false

  if (typeof window !== 'undefined') {
    try {
      window.localStorage.removeItem(storageKey.value)
    }
    catch {
      // Ignore storage errors
    }
  }
}

const onCopyProps = async () => {
  const parts: string[] = []
  if (Number(scaleVal.value.toFixed(2)) !== 1) parts.push(`:scale="${Number(scaleVal.value.toFixed(2))}"`)
  if (Math.round(offsetXVal.value) !== 0) parts.push(`:offset-x="${Math.round(offsetXVal.value)}"`)
  if (Math.round(offsetYVal.value) !== 0) parts.push(`:offset-y="${Math.round(offsetYVal.value)}"`)
  if (Math.round(cropTopVal.value) !== 0) parts.push(`:crop-top="${Math.round(cropTopVal.value)}"`)
  if (Math.round(cropRightVal.value) !== 0) parts.push(`:crop-right="${Math.round(cropRightVal.value)}"`)
  if (Math.round(cropBottomVal.value) !== 0) parts.push(`:crop-bottom="${Math.round(cropBottomVal.value)}"`)
  if (Math.round(cropLeftVal.value) !== 0) parts.push(`:crop-left="${Math.round(cropLeftVal.value)}"`)

  const text = parts.length > 0 ? parts.join(' ') : ':scale="1"'
  try {
    await navigator.clipboard.writeText(text)
    copied.value = true
    setTimeout(() => {
      copied.value = false
    }, 1500)
  }
  catch {
    // Clipboard might be unavailable in non-secure contexts
  }
}

const onKeyDown = (e: KeyboardEvent) => {
  if (e.key === 'Escape' && isOpen.value) {
    closeEditor()
  }
}

onMounted(() => {
  loadFromStorage()
  if (isDev && typeof window !== 'undefined') {
    window.addEventListener('keydown', onKeyDown)
  }
})

onBeforeUnmount(() => {
  stopDragListeners()
  if (isDev && typeof window !== 'undefined') {
    window.removeEventListener('keydown', onKeyDown)
  }
})

const imageStyle = computed(() => {
  const s = scaleVal.value
  const ox = offsetXVal.value
  const oy = offsetYVal.value
  const ct = cropTopVal.value
  const cr = cropRightVal.value
  const cb = cropBottomVal.value
  const cl = cropLeftVal.value

  const style: Record<string, string> = {
    transform: `translate(${ox}px, ${oy}px) scale(${s})`,
    transformOrigin: 'center center',
    clipPath: `inset(${ct}% ${cr}% ${cb}% ${cl}%)`,
  }
  if (props.maxHeight) {
    style.maxHeight = props.maxHeight
  }
  return style
})
</script>

<template>
  <div
    ref="containerRef"
    class="bento-image-container relative inline-flex items-end justify-center overflow-hidden select-none group max-w-full max-h-full"
    :class="[
      roundedClass,
      isEditorEnabled ? (isOpen ? 'cursor-grab active:cursor-grabbing ring-2 ring-[#0E7683]/60 rounded-lg' : 'cursor-pointer') : 'pointer-events-none',
    ]"
    @click.stop="onToggleEditor"
    @pointerdown.stop="onPointerDown"
    @mousedown.stop
  >
    <img
      :src="src"
      :alt="alt"
      :class="['pointer-events-none select-none block', imgClass, roundedClass]"
      :style="imageStyle"
      draggable="false"
    />

    <button
      v-if="isEditorEnabled"
      type="button"
      title="Масштаб / Обрезка"
      class="absolute top-1.5 right-1.5 z-20 inline-flex items-center justify-center w-6 h-6 rounded-full text-[11px] font-bold transition-opacity duration-150 shadow-sm border"
      :class="isOpen ? 'opacity-100 bg-[#0E7683] text-white border-[#005E7F]' : 'opacity-0 group-hover:opacity-100 bg-white/95 text-[#1F1F22] border-[#DCE0EC] hover:border-[#0E7683] hover:text-[#0E7683]'"
      @click.stop="onToggleEditor"
      @pointerdown.stop
      @mousedown.stop
    >
      ✎
    </button>

    <Teleport to="body">
      <div
        v-if="isEditorEnabled && isOpen"
        class="fixed z-[9999] w-[280px] rounded-[14px] bg-white border border-[#DCE0EC] shadow-[0_14px_34px_rgba(24,39,51,0.18)] p-3 text-[#1F1F22] select-none"
        :style="{ top: `${popoverPos.top}px`, left: `${popoverPos.left}px`, fontFamily: `'SBSansText', sans-serif` }"
        @click.stop
        @pointerdown.stop
        @mousedown.stop
      >
        <div class="flex items-center justify-between gap-2 pb-2 border-b border-[#EEF1F6]">
          <div class="flex items-center gap-1.5 min-w-0">
            <span class="text-[12px] font-bold text-[#1F1F22] truncate">Масштаб / Обрезка</span>
            <span class="px-1.5 py-0.5 rounded bg-[#F2F4F7] text-[9.5px] font-semibold text-[#596068] truncate">{{ id }}</span>
          </div>
          <button
            type="button"
            class="w-5 h-5 inline-flex items-center justify-center rounded-md text-[#596068] hover:bg-[#F2F4F7] hover:text-[#1F1F22] text-[13px] font-bold"
            @click.stop="closeEditor"
          >
            ×
          </button>
        </div>

        <div class="mt-2 flex items-center justify-between text-[10px] text-[#596068]">
          <span>Перетащите фото для сдвига</span>
          <span class="font-mono text-[#1F1F22]">X: {{ offsetXVal }} · Y: {{ offsetYVal }}</span>
        </div>

        <div class="mt-2.5 space-y-2">
          <div>
            <div class="flex items-center justify-between text-[11px] font-semibold mb-0.5">
              <span>Масштаб</span>
              <span class="font-mono text-[#0E7683]">{{ scaleVal.toFixed(2) }}×</span>
            </div>
            <input
              v-model.number="scaleVal"
              type="range"
              min="0.5"
              max="2"
              step="0.02"
              class="w-full accent-[#0E7683] h-1.5 cursor-pointer"
            />
          </div>

          <div class="pt-1 border-t border-[#F2F4F7]">
            <div class="text-[10.5px] font-bold text-[#4A5058] mb-1.5">Обрезка (0–45%)</div>
            <div class="grid grid-cols-2 gap-x-2.5 gap-y-1.5">
              <label class="block">
                <div class="flex justify-between text-[10px] text-[#596068]">
                  <span>Верх</span>
                  <span class="font-mono text-[#1F1F22]">{{ cropTopVal }}%</span>
                </div>
                <input v-model.number="cropTopVal" type="range" min="0" max="45" step="1" class="w-full accent-[#0E7683] h-1 cursor-pointer" />
              </label>

              <label class="block">
                <div class="flex justify-between text-[10px] text-[#596068]">
                  <span>Низ</span>
                  <span class="font-mono text-[#1F1F22]">{{ cropBottomVal }}%</span>
                </div>
                <input v-model.number="cropBottomVal" type="range" min="0" max="45" step="1" class="w-full accent-[#0E7683] h-1 cursor-pointer" />
              </label>

              <label class="block">
                <div class="flex justify-between text-[10px] text-[#596068]">
                  <span>Лево</span>
                  <span class="font-mono text-[#1F1F22]">{{ cropLeftVal }}%</span>
                </div>
                <input v-model.number="cropLeftVal" type="range" min="0" max="45" step="1" class="w-full accent-[#0E7683] h-1 cursor-pointer" />
              </label>

              <label class="block">
                <div class="flex justify-between text-[10px] text-[#596068]">
                  <span>Право</span>
                  <span class="font-mono text-[#1F1F22]">{{ cropRightVal }}%</span>
                </div>
                <input v-model.number="cropRightVal" type="range" min="0" max="45" step="1" class="w-full accent-[#0E7683] h-1 cursor-pointer" />
              </label>
            </div>
          </div>
        </div>

        <div class="mt-3 pt-2 border-t border-[#EEF1F6] flex items-center justify-between gap-2">
          <button
            type="button"
            class="px-2.5 py-1 rounded-[8px] border border-[#DCE0EC] bg-[#F8FAFC] hover:bg-[#F2F4F7] text-[11px] font-semibold text-[#4A5058]"
            @click.stop="onReset"
          >
            Сброс
          </button>
          <button
            type="button"
            class="px-3 py-1 rounded-[8px] text-[11px] font-semibold text-white transition-colors"
            :class="copied ? 'bg-[#0B7A43]' : 'bg-[#0E7683] hover:bg-[#005E7F]'"
            @click.stop="onCopyProps"
          >
            {{ copied ? 'Скопировано' : 'Копировать' }}
          </button>
        </div>
      </div>
    </Teleport>
  </div>
</template>
