<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { onSlideEnter, onSlideLeave, useNav, useSlideContext } from '@slidev/client'

const { $clicks } = useSlideContext()
const { isPrintMode } = useNav()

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

const showAnnotations0 = computed(() => !isPrintMode.value && phase.value === 'idle')
const showAnnotations1 = computed(() => !isPrintMode.value && phase.value === 'detail')
const showAnnotations2 = computed(() => isPrintMode.value || phase.value === 'pii')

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
  resetToTraces()
})

onBeforeUnmount(() => {
  clearTimers()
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
      <div class="relative w-full h-full">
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

        <!-- Animated SVG Leader-Line Arrows (viewBox matches 402x226 inner box) -->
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

          <!-- State 0 Arrows -->
          <g v-if="showAnnotations0" class="lf-ann-group">
            <!-- Bottom-left pill -> Row 1 prompt injection -->
            <path
              d="M 190 492 Q 245 320 455 152"
              stroke="#0E7683"
              stroke-width="2.6"
              stroke-linecap="round"
              marker-end="url(#lf-arrow)"
              class="lf-leader-line"
            />
            <!-- Bottom-right pill -> Row 2 normal balance check -->
            <path
              d="M 810 492 Q 750 330 615 190"
              stroke="#0E7683"
              stroke-width="2.6"
              stroke-linecap="round"
              marker-end="url(#lf-arrow)"
              class="lf-leader-line"
            />
          </g>

          <!-- State 1 Arrows -->
          <g v-if="showAnnotations1" class="lf-ann-group">
            <!-- Bottom-left pill -> tool:get_b2b_accounts_balances -->
            <path
              d="M 165 446 Q 75 315 128 175"
              stroke="#0E7683"
              stroke-width="2.6"
              stroke-linecap="round"
              marker-end="url(#lf-arrow)"
              class="lf-leader-line"
            />
            <!-- Mid-left pill -> llm_as_a_jud... 1.00 -->
            <path
              d="M 185 256 Q 235 190 182 122"
              stroke="#0E7683"
              stroke-width="2.6"
              stroke-linecap="round"
              marker-end="url(#lf-arrow)"
              class="lf-leader-line"
            />
            <!-- Bottom-right Corrected Output pill -> BY02B***********0010 -->
            <path
              d="M 760 494 Q 735 455 710 416"
              stroke="#0E7683"
              stroke-width="2.6"
              stroke-linecap="round"
              marker-end="url(#lf-arrow)"
              class="lf-leader-line"
            />
          </g>

          <!-- State 2 Arrows -->
          <g v-if="showAnnotations2" class="lf-ann-group">
            <!-- Mid-left pill -> Input [CARD_1], [PHONE_1], [ACCOUNT_1] -->
            <path
              d="M 388 260 Q 430 266 472 276"
              stroke="#0E7683"
              stroke-width="2.6"
              stroke-linecap="round"
              marker-end="url(#lf-arrow)"
              class="lf-leader-line"
            />
            <!-- Bottom-left pill -> Output policy block -->
            <path
              d="M 255 478 Q 365 425 452 368"
              stroke="#0E7683"
              stroke-width="2.6"
              stroke-linecap="round"
              marker-end="url(#lf-arrow)"
              class="lf-leader-line"
            />
            <!-- Corrected Output box pill -> pii_protected_count: 3 -->
            <path
              d="M 680 452 Q 645 494 612 526"
              stroke="#0E7683"
              stroke-width="2.6"
              stroke-linecap="round"
              marker-end="url(#lf-arrow)"
              class="lf-leader-line"
            />
          </g>
        </svg>

        <!-- State 0 Callout Pills -->
        <div v-if="showAnnotations0" class="lf-ann-group absolute inset-0 pointer-events-none">
          <div class="lf-pill-callout" style="left: 8px; bottom: 6px;">
            Атака на промпт → отсечена
          </div>
          <div class="lf-pill-callout" style="right: 8px; bottom: 6px;">
            Каждый диалог под аудитом
          </div>
        </div>

        <!-- State 1 Callout Pills -->
        <div v-if="showAnnotations1" class="lf-ann-group absolute inset-0 pointer-events-none">
          <div class="lf-pill-callout" style="left: 6px; top: 45%;">
            2. Оценка судьи: 1.00 (норма)
          </div>
          <div class="lf-pill-callout" style="left: 6px; bottom: 26px;">
            1. Инструмент: get_b2b_accounts_balances
          </div>
          <div class="lf-pill-callout" style="right: 8px; bottom: 6px;">
            3. IBAN замаскирован в ответе
          </div>
        </div>

        <!-- State 2 Callout Pills -->
        <div v-if="showAnnotations2" class="lf-ann-group absolute inset-0 pointer-events-none">
          <div class="lf-pill-callout" style="left: 4px; top: 42.5%;">
            1. Карта, тел. и счёт скрыты до LLM
          </div>
          <div class="lf-pill-callout" style="left: 6px; bottom: 12px;">
            2. Запрос отсечён политикой
          </div>
          <div class="lf-pill-callout" style="right: 22px; top: 71.5%;">
            3. Скрыто данных: 3 · Судья 1.00
          </div>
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
  background: rgba(255, 255, 255, 0.96);
  border: 1.5px solid #0E7683;
  border-radius: 9999px;
  padding: 2px 6.5px;
  font-size: 8.2px;
  font-weight: 700;
  line-height: 1.25;
  color: #1F1F22;
  white-space: nowrap;
  box-shadow: 0 3px 10px rgba(14, 118, 131, 0.14);
}

.lf-ann-group {
  animation: lf-ann-fade 320ms cubic-bezier(0.22, 1, 0.36, 1) forwards;
}

.lf-leader-line {
  stroke-dasharray: 420;
  stroke-dashoffset: 420;
  animation: lf-draw-line 420ms cubic-bezier(0.22, 1, 0.36, 1) forwards;
}

@keyframes lf-ann-fade {
  from {
    opacity: 0;
    transform: translateY(3px);
  }
  to {
    opacity: 1;
    transform: translateY(0);
  }
}

@keyframes lf-draw-line {
  to {
    stroke-dashoffset: 0;
  }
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
