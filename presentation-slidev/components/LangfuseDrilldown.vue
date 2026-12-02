<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { onSlideEnter, onSlideLeave, useNav, useSlideContext } from '@slidev/client'
import {
  buildLeaderPath,
  LANGFUSE_CALLOUTS,
  type CalloutItem,
  type CalloutStep,
} from '../data/langfuseCallouts'

const { $clicks } = useSlideContext()
const { isPrintMode } = useNav()

const isDev = import.meta.env.DEV
const showDevControls = computed(() => isDev && !isPrintMode.value)
const editMode = ref(false)
const copied = ref(false)
const stageRef = ref<HTMLElement | null>(null)

const editableCallouts = ref<CalloutItem[]>(LANGFUSE_CALLOUTS.map((item) => ({ ...item })))

type DragKind = 'pill' | 'tip'
let activeDrag: { id: string; kind: DragKind } | null = null
let copyTimer: ReturnType<typeof setTimeout> | undefined

type AnimPhase = 'idle' | 'glide1' | 'tap1' | 'detail' | 'glide2' | 'tap2' | 'pii'

const phase = ref<AnimPhase>('idle')
const piiPulse = ref(false)
const timers: ReturnType<typeof setTimeout>[] = []

function clearTimers() {
  while (timers.length) {
    const id = timers.pop()
    if (id !== undefined) clearTimeout(id)
  }
}

function resetToTraces() {
  clearTimers()
  piiPulse.value = false
  phase.value = 'idle'
}

function runDrilldownSequence() {
  clearTimers()
  piiPulse.value = false
  phase.value = 'idle'

  requestAnimationFrame(() => {
    requestAnimationFrame(() => {
      phase.value = 'glide1'
    })
  })

  timers.push(
    setTimeout(() => {
      phase.value = 'tap1'
    }, 450),
  )

  timers.push(
    setTimeout(() => {
      phase.value = 'detail'
    }, 650),
  )
}

function runPiiSequence(animateCursor: boolean) {
  clearTimers()
  if (!animateCursor) {
    piiPulse.value = false
    phase.value = 'pii'
    return
  }

  phase.value = 'detail'
  requestAnimationFrame(() => {
    requestAnimationFrame(() => {
      phase.value = 'glide2'
    })
  })

  timers.push(
    setTimeout(() => {
      phase.value = 'tap2'
    }, 450),
  )

  timers.push(
    setTimeout(() => {
      phase.value = 'pii'
      piiPulse.value = true
      timers.push(
        setTimeout(() => {
          piiPulse.value = false
        }, 950),
      )
    }, 650),
  )
}

const activeStep = computed<0 | 1 | 2>(() => {
  if (isPrintMode.value) return 2
  const c = $clicks.value ?? 0
  if (c >= 2) return 2
  if (c >= 1) return 1
  return 0
})

const showTraces = computed(() => {
  if (isPrintMode.value) return false
  return phase.value === 'idle' || phase.value === 'glide1' || phase.value === 'tap1'
})

const showDetail = computed(() => {
  if (isPrintMode.value) return false
  return phase.value === 'detail' || phase.value === 'glide2' || phase.value === 'tap2'
})

const showPii = computed(() => {
  if (isPrintMode.value) return true
  return phase.value === 'pii'
})

const showAnnotations0 = computed(() => showTraces.value)
const showAnnotations1 = computed(() => showDetail.value)
const showAnnotations2 = computed(() => showPii.value)

function isStepVisible(step: CalloutStep): boolean {
  if (step === 0) return showAnnotations0.value
  if (step === 1) return showAnnotations1.value
  return showAnnotations2.value
}

const calloutsByStep = computed<Record<CalloutStep, CalloutItem[]>>(() => ({
  0: editableCallouts.value.filter((c) => c.step === 0),
  1: editableCallouts.value.filter((c) => c.step === 1),
  2: editableCallouts.value.filter((c) => c.step === 2),
}))

const cursorVisible = computed(() => {
  if (isPrintMode.value) return false
  return (
    phase.value === 'glide1' ||
    phase.value === 'tap1' ||
    phase.value === 'glide2' ||
    phase.value === 'tap2'
  )
})

const cursorTarget = computed<'idle' | 'target1' | 'target2'>(() => {
  if (phase.value === 'glide1' || phase.value === 'tap1') return 'target1'
  if (phase.value === 'glide2' || phase.value === 'tap2') return 'target2'
  return 'idle'
})

const cursorTapped = computed(() => phase.value === 'tap1' || phase.value === 'tap2')

const captionText = computed(() => {
  if (showPii.value) return 'Защита данных: [CARD_1], [PHONE_1], [ACCOUNT_1]'
  if (showDetail.value) return 'Детализация трейса: инструменты и скор судьи'
  return 'Живые трейсы Langfuse: список диалогов'
})

function onPointerMove(e: PointerEvent) {
  if (!activeDrag || !stageRef.value) return
  const rect = stageRef.value.getBoundingClientRect()
  if (rect.width <= 0 || rect.height <= 0) return

  const nx = Math.round(Math.max(0, Math.min(1000, ((e.clientX - rect.left) / rect.width) * 1000)))
  const ny = Math.round(Math.max(0, Math.min(562, ((e.clientY - rect.top) / rect.height) * 562)))

  const target = editableCallouts.value.find((c) => c.id === activeDrag?.id)
  if (!target) return

  if (activeDrag.kind === 'pill') {
    target.x = nx
    target.y = ny
  } else {
    target.tx = nx
    target.ty = ny
  }
}

function stopDrag() {
  activeDrag = null
  window.removeEventListener('pointermove', onPointerMove)
  window.removeEventListener('pointerup', stopDrag)
}

function startDrag(e: PointerEvent, id: string, kind: DragKind) {
  if (!editMode.value || !showDevControls.value) return
  e.preventDefault()
  e.stopPropagation()
  activeDrag = { id, kind }
  window.addEventListener('pointermove', onPointerMove)
  window.addEventListener('pointerup', stopDrag)
}

async function copyCalloutsConfig() {
  const payload = JSON.stringify(editableCallouts.value, null, 2)
  try {
    await navigator.clipboard.writeText(payload)
    copied.value = true
    if (copyTimer !== undefined) clearTimeout(copyTimer)
    copyTimer = setTimeout(() => {
      copied.value = false
    }, 1500)
  } catch {
    // Fallback if clipboard API is unavailable
    console.info('[LangfuseCallouts]', payload)
  }
}

watch(
  activeStep,
  (next, prev) => {
    if (isPrintMode.value) {
      clearTimers()
      phase.value = 'pii'
      return
    }
    if (next === 0) {
      resetToTraces()
    } else if (next === 1) {
      if (prev === 0) {
        runDrilldownSequence()
      } else {
        clearTimers()
        piiPulse.value = false
        phase.value = 'detail'
      }
    } else {
      runPiiSequence(prev === 1)
    }
  },
  { immediate: true },
)

onSlideEnter(() => {
  if (isPrintMode.value || activeStep.value === 2) {
    clearTimers()
    phase.value = 'pii'
  } else if (activeStep.value === 1) {
    clearTimers()
    phase.value = 'detail'
  } else {
    resetToTraces()
  }
})

onSlideLeave(() => {
  stopDrag()
  resetToTraces()
})

onBeforeUnmount(() => {
  stopDrag()
  clearTimers()
  if (copyTimer !== undefined) clearTimeout(copyTimer)
})
</script>

<template>
  <div class="sl-enter-up sl-d1 sl-callout sl-border-beam p-3.5 flex flex-col gap-2.5">
    <div class="flex items-center justify-between gap-2">
      <span class="text-[11px] font-extrabold text-[#1F1F22] leading-tight whitespace-nowrap transition-opacity duration-300">
        {{ captionText }}
      </span>
      <div class="flex items-center gap-1.5 shrink-0">
        <div class="flex items-center gap-1" aria-hidden="true">
          <span
            v-for="idx in [0, 1, 2]"
            :key="idx"
            class="w-1.5 h-1.5 rounded-full transition-all duration-300"
            :class="activeStep === idx ? 'bg-[#0E7683] scale-110' : 'bg-[#DCE0EC]'"
          />
        </div>
        <button
          v-if="showDevControls"
          type="button"
          class="px-1.5 py-0.5 rounded text-[9px] font-bold border transition-colors cursor-pointer"
          :class="
            editMode
              ? 'bg-[#0E7683] text-white border-[#0E7683]'
              : 'bg-white text-[#4A5058] border-[#DCE0EC] hover:border-[#0E7683]'
          "
          title="Режим редактирования выносок (только в dev)"
          @click.stop="editMode = !editMode"
        >
          Ред.
        </button>
        <button
          v-if="showDevControls && editMode"
          type="button"
          class="px-1.5 py-0.5 rounded text-[9px] font-bold border border-[#0E7683] bg-[#E6F5EE] text-[#0B7A43] cursor-pointer"
          title="Скопировать JSON-конфиг выносок"
          @click.stop="copyCalloutsConfig"
        >
          {{ copied ? 'Скопировано' : 'Копировать' }}
        </button>
        <span class="sl-badge sl-badge-green shrink-0">Langfuse</span>
      </div>
    </div>

    <div
      class="relative h-[238px] w-full rounded-lg border bg-white p-1.5 flex items-center justify-center overflow-hidden transition-colors duration-300"
      :class="[
        showPii ? 'border-[#21A19A]/75' : 'border-[#DCE0EC]',
        piiPulse ? 'lf-pii-pulse' : '',
      ]"
    >
      <div ref="stageRef" class="relative w-full h-full">
        <!-- State 0: Traces list -->
        <img
          src="/assets/el_langfuse_traces.png"
          alt="Живые трейсы Langfuse: список диалогов"
          class="lf-layer max-h-full max-w-full object-contain rounded select-none pointer-events-none"
          :class="showTraces ? 'lf-layer-in' : 'lf-layer-out'"
          draggable="false"
        />

        <!-- State 1: Trace detail (tool spans & llm_as_a_judge) -->
        <img
          src="/assets/el_langfuse_trace_detail.png"
          alt="Детализация трейса: инструменты и скор судьи"
          class="lf-layer max-h-full max-w-full object-contain rounded select-none pointer-events-none"
          :class="showDetail ? 'lf-layer-in' : 'lf-layer-out'"
          draggable="false"
        />

        <!-- State 2: Zero-PII masked input trace -->
        <img
          src="/assets/el_langfuse_pii_masked.png"
          alt="Личные данные скрыты до LLM: [CARD_1], [PHONE_1], [ACCOUNT_1]"
          class="lf-layer max-h-full max-w-full object-contain rounded select-none pointer-events-none"
          :class="showPii ? 'lf-layer-in' : 'lf-layer-out'"
          draggable="false"
        />

        <!-- Animated SVG Leader-Line Arrows (viewBox matches 1000x562 stage) -->
        <svg
          class="absolute inset-0 w-full h-full pointer-events-none z-10"
          viewBox="0 0 1000 562"
          fill="none"
          aria-hidden="true"
        >
          <defs>
            <marker
              id="lf-arrow"
              viewBox="0 0 10 10"
              refX="8"
              refY="5"
              markerWidth="6"
              markerHeight="6"
              orient="auto-start-reverse"
            >
              <path d="M 1 1.5 L 8.5 5 L 1 8.5 z" fill="#0E7683" />
            </marker>
          </defs>

          <g
            v-for="step in ([0, 1, 2] as const)"
            :key="`svg-step-${step}`"
            :class="[
              isStepVisible(step) ? 'lf-ann-in' : 'lf-ann-out',
              editMode ? 'lf-ann-edit' : '',
            ]"
          >
            <path
              v-for="item in calloutsByStep[step]"
              :key="item.id"
              :d="buildLeaderPath(item)"
              stroke="#0E7683"
              stroke-width="2.6"
              stroke-linecap="round"
              marker-end="url(#lf-arrow)"
              class="lf-leader-line"
            />
          </g>
        </svg>

        <!-- Callout Pills & Dev Drag Handles -->
        <div
          v-for="step in ([0, 1, 2] as const)"
          :key="`pills-step-${step}`"
          class="absolute inset-0 pointer-events-none"
          :class="isStepVisible(step) ? 'lf-ann-in' : 'lf-ann-out'"
        >
          <div
            v-for="item in calloutsByStep[step]"
            :key="item.id"
            class="lf-pill-callout select-none"
            :class="
              editMode && isStepVisible(step)
                ? 'pointer-events-auto cursor-grab active:cursor-grabbing ring-2 ring-[#21A19A]/45'
                : 'pointer-events-none'
            "
            :style="{
              left: `${item.x / 10}%`,
              top: `${item.y / 5.62}%`,
              fontSize: `${item.fontSize}px`,
            }"
            @pointerdown="startDrag($event, item.id, 'pill')"
            @click.stop
          >
            {{ item.label }}
          </div>

          <button
            v-for="item in editMode && isStepVisible(step) ? calloutsByStep[step] : []"
            :key="`tip-${item.id}`"
            type="button"
            class="lf-tip-handle pointer-events-auto cursor-grab active:cursor-grabbing"
            :style="{
              left: `${item.tx / 10}%`,
              top: `${item.ty / 5.62}%`,
            }"
            :title="`Кончик стрелки: ${item.label}`"
            @pointerdown="startDrag($event, item.id, 'tip')"
            @click.stop
          />
        </div>

        <!-- Phase 2: Expanding Malachite click ripple -->
        <div
          v-if="!isPrintMode && (phase === 'tap1' || phase === 'tap2')"
          class="lf-ripple pointer-events-none"
          :class="phase === 'tap2' ? 'lf-ripple-t2' : 'lf-ripple-t1'"
          aria-hidden="true"
        />

        <!-- Crisp monochrome SVG mouse cursor -->
        <div
          v-if="!isPrintMode"
          class="lf-cursor pointer-events-none"
          :class="{
            'lf-cursor-visible': cursorVisible,
            'lf-cursor-t1': cursorTarget === 'target1',
            'lf-cursor-t2': cursorTarget === 'target2',
            'lf-cursor-tap': cursorTapped,
          }"
          aria-hidden="true"
        >
          <svg width="22" height="22" viewBox="0 0 24 24" fill="none">
            <path
              d="M4.5 3.5L11 20.5L13.8 13.8L20.5 11L4.5 3.5Z"
              fill="#FFFFFF"
              stroke="#1C1D1F"
              stroke-width="1.75"
              stroke-linejoin="round"
            />
          </svg>
        </div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.lf-layer {
  position: absolute;
  inset: 0;
  margin: auto;
  transition:
    opacity 400ms cubic-bezier(0.22, 1, 0.36, 1),
    transform 400ms cubic-bezier(0.22, 1, 0.36, 1);
}

.lf-layer-in {
  opacity: 1;
  transform: scale(1);
}

.lf-layer-out {
  opacity: 0;
  transform: scale(0.985);
}

.lf-pill-callout {
  position: absolute;
  z-index: 12;
  transform: translate(-50%, -50%);
  background: rgba(255, 255, 255, 0.96);
  border: 1.5px solid #0E7683;
  border-radius: 9999px;
  padding: 2px 6.5px;
  font-weight: 700;
  line-height: 1.25;
  color: #1F1F22;
  white-space: nowrap;
  box-shadow: 0 3px 10px rgba(14, 118, 131, 0.14);
}

.lf-tip-handle {
  position: absolute;
  z-index: 16;
  width: 12px;
  height: 12px;
  border-radius: 9999px;
  background: #ffffff;
  border: 2px solid #0E7683;
  transform: translate(-50%, -50%);
  box-shadow: 0 2px 6px rgba(14, 118, 131, 0.35);
}

.lf-ann-in {
  opacity: 1;
  transform: translateY(0);
  transition:
    opacity 320ms cubic-bezier(0.22, 1, 0.36, 1),
    transform 320ms cubic-bezier(0.22, 1, 0.36, 1);
}

.lf-ann-out {
  opacity: 0;
  transform: translateY(2px);
  pointer-events: none;
  transition:
    opacity 400ms cubic-bezier(0.22, 1, 0.36, 1),
    transform 400ms cubic-bezier(0.22, 1, 0.36, 1);
}

.lf-leader-line {
  stroke-dasharray: 520;
  stroke-dashoffset: 520;
  transition: stroke-dashoffset 420ms cubic-bezier(0.22, 1, 0.36, 1);
}

.lf-ann-in .lf-leader-line {
  stroke-dashoffset: 0;
}

.lf-ann-edit .lf-leader-line {
  stroke-dasharray: none;
  stroke-dashoffset: 0;
  transition: none;
}

.lf-pii-pulse {
  animation: lf-malachite-pulse 900ms cubic-bezier(0.22, 1, 0.36, 1) forwards;
}

@keyframes lf-malachite-pulse {
  0% {
    box-shadow: 0 0 0 0 rgba(33, 161, 154, 0.38);
  }
  55% {
    box-shadow: 0 0 0 6px rgba(33, 161, 154, 0.14);
  }
  100% {
    box-shadow: 0 0 0 0 rgba(33, 161, 154, 0);
  }
}

.lf-cursor {
  position: absolute;
  left: 78%;
  top: 72%;
  z-index: 20;
  opacity: 0;
  transform: translate(-3px, -3px) scale(1);
  filter: drop-shadow(0 3px 6px rgba(15, 23, 42, 0.22));
  transition:
    left 450ms cubic-bezier(0.22, 1, 0.36, 1),
    top 450ms cubic-bezier(0.22, 1, 0.36, 1),
    transform 160ms cubic-bezier(0.22, 1, 0.36, 1),
    opacity 180ms ease;
}

.lf-cursor-visible {
  opacity: 1;
}

.lf-cursor-t1 {
  left: 48%;
  top: 23%;
}

.lf-cursor-t2 {
  left: 68%;
  top: 23%;
}

.lf-cursor-tap {
  transform: translate(-3px, -3px) scale(0.88);
}

.lf-ripple {
  position: absolute;
  width: 14px;
  height: 14px;
  border-radius: 9999px;
  border: 2px solid #0E7683;
  background: rgba(33, 161, 154, 0.2);
  transform: translate(-50%, -50%) scale(0.5);
  z-index: 15;
  animation: lf-click-ripple 380ms cubic-bezier(0.22, 1, 0.36, 1) forwards;
}

.lf-ripple-t1 {
  left: 48%;
  top: 23%;
}

.lf-ripple-t2 {
  left: 68%;
  top: 23%;
}

@keyframes lf-click-ripple {
  0% {
    opacity: 0.95;
    transform: translate(-50%, -50%) scale(0.5);
  }
  100% {
    opacity: 0;
    transform: translate(-50%, -50%) scale(3);
  }
}
</style>
