<script setup lang="ts">
import { computed, nextTick, ref } from 'vue'
import { TransitionPresets, useTransition } from '@vueuse/core'
import { onSlideEnter, onSlideLeave, useNav } from '@slidev/client'

const props = withDefaults(
  defineProps<{
    to: number
    from?: number
    duration?: number
    delay?: number
    prefix?: string
    suffix?: string
    decimals?: number
  }>(),
  {
    from: 0,
    duration: 900,
    delay: 450,
    prefix: '',
    suffix: '',
    decimals: 0,
  },
)

const { isPrintMode } = useNav()
const source = ref(props.to)
const instant = ref(false)
let delayTimer: ReturnType<typeof setTimeout> | null = null

const clearDelayTimer = () => {
  if (delayTimer !== null) {
    clearTimeout(delayTimer)
    delayTimer = null
  }
}

const output = useTransition(source, {
  duration: computed(() => (instant.value || isPrintMode.value ? 0 : props.duration)),
  transition: TransitionPresets.easeOutCubic,
})

const formatted = computed(() => {
  const value = output.value
  if (props.decimals > 0) {
    return value.toFixed(props.decimals)
  }
  return String(Math.round(value))
})

onSlideLeave(() => {
  clearDelayTimer()
  instant.value = true
  source.value = props.from
})

onSlideEnter(async () => {
  clearDelayTimer()

  if (isPrintMode.value || props.from === props.to) {
    instant.value = true
    source.value = props.to
    return
  }

  instant.value = true
  source.value = props.from
  await nextTick()

  const startCount = () => {
    requestAnimationFrame(() => {
      instant.value = false
      source.value = props.to
    })
  }

  if (props.delay > 0) {
    delayTimer = setTimeout(startCount, props.delay)
  } else {
    startCount()
  }
})
</script>

<template>
  <span class="sl-countup">{{ prefix }}{{ formatted }}{{ suffix }}</span>
</template>

<style scoped>
.sl-countup {
  display: inline-block;
  font-variant-numeric: tabular-nums;
}
</style>
