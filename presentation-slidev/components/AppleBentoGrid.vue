<script setup lang="ts">
import { computed } from 'vue'
import '../styles/index.css'

interface Props {
  /** Number of grid columns (12 recommended for Apple asymmetric spans) */
  columns?: number
  /** Explicit row template, e.g. 'repeat(4, minmax(0, 1fr))' */
  rows?: string
  /** Grid gutter in px (Apple Keynote uses 10px–12px on 16:9 slides) */
  gap?: number
  /** Outer stage padding in px */
  padding?: number
  /** Light (#f5f8fc) or Dark (#000000) Apple Keynote stage */
  theme?: 'light' | 'dark'
  /** Enable staggered CSS entrance animation */
  animate?: boolean
}

const props = withDefaults(defineProps<Props>(), {
  columns: 12,
  rows: 'repeat(4, minmax(0, 1fr))',
  gap: 10,
  padding: 0,
  theme: 'light',
  animate: true,
})

const stageClass = computed(() => [
  'apple-bento-stage',
  props.theme === 'dark' ? 'bento-theme-dark' : '',
  props.animate ? 'bento-animate' : '',
])

const gridStyle = computed(() => ({
  gridTemplateColumns: `repeat(${props.columns}, minmax(0, 1fr))`,
  gridTemplateRows: props.rows,
  gap: `${props.gap}px`,
}))

const stageStyle = computed(() => ({
  padding: `${props.padding}px`,
}))
</script>

<template>
  <div :class="stageClass" :style="stageStyle">
    <div class="apple-bento-grid" :style="gridStyle">
      <slot />
    </div>
  </div>
</template>
