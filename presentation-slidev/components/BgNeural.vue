<script setup lang="ts">
withDefaults(
  defineProps<{
    color?: string
    opacity?: number
    rotate?: number
    size?: number
  }>(),
  {
    color: '#21A038',
    opacity: 0.08,
    rotate: -12,
    size: 320,
  },
)
</script>

<template>
  <div
    class="inline-flex items-center justify-center select-none"
    :style="{
      width: `${size}px`,
      height: `${size}px`,
      opacity,
      transform: `rotate(${rotate}deg)`,
      color,
    }"
  >
    <svg
      viewBox="0 0 240 240"
      fill="none"
      xmlns="http://www.w3.org/2000/svg"
      class="w-full h-full"
      style="pointer-events: none;"
    >
      <!-- Connection Edges -->
      <g stroke="currentColor" stroke-width="2" stroke-opacity="0.55" stroke-linecap="round">
        <line x1="48" y1="68" x2="120" y2="50" />
        <line x1="48" y1="68" x2="112" y2="120" />
        <line x1="48" y1="168" x2="112" y2="120" />
        <line x1="48" y1="168" x2="126" y2="190" />
        <line x1="120" y1="50" x2="190" y2="84" />
        <line x1="120" y1="50" x2="112" y2="120" />
        <line x1="112" y1="120" x2="190" y2="84" />
        <line x1="112" y1="120" x2="188" y2="164" />
        <line x1="112" y1="120" x2="126" y2="190" />
        <line x1="126" y1="190" x2="188" y2="164" />
        <line x1="190" y1="84" x2="188" y2="164" />
      </g>
      <!-- Dashed Data Orbit -->
      <circle cx="118" cy="120" r="92" stroke="currentColor" stroke-width="1.25" stroke-dasharray="5 7" stroke-opacity="0.35" />
      <!-- Secondary Nodes -->
      <circle cx="48" cy="68" r="11" fill="currentColor" fill-opacity="0.16" stroke="currentColor" stroke-width="2.5" />
      <circle cx="48" cy="168" r="11" fill="currentColor" fill-opacity="0.16" stroke="currentColor" stroke-width="2.5" />
      <circle cx="120" cy="50" r="12" fill="currentColor" fill-opacity="0.16" stroke="currentColor" stroke-width="2.5" />
      <circle cx="126" cy="190" r="10" fill="currentColor" fill-opacity="0.16" stroke="currentColor" stroke-width="2.5" />
      <circle cx="190" cy="84" r="13" fill="currentColor" fill-opacity="0.2" stroke="currentColor" stroke-width="2.5" />
      <circle cx="188" cy="164" r="11" fill="currentColor" fill-opacity="0.16" stroke="currentColor" stroke-width="2.5" />
      <!-- Central Hub Node -->
      <circle cx="112" cy="120" r="20" fill="currentColor" fill-opacity="0.22" stroke="currentColor" stroke-width="3" />
      <circle cx="112" cy="120" r="7" fill="currentColor" />
    </svg>
  </div>
</template>

<studio lang="yaml">
description: Декоративная векторная нейросеть и граф связей для фона
category: Background Vectors
snippet: |
  <v-drag pos="680,260,260,_">
    <BgNeural :size="240" :opacity="0.08" :rotate="-10" />
  </v-drag>
preview: <BgNeural :size="96" :opacity="0.55" :rotate="-8" />
props:
  color:
    label: Цвет
    control: color
  opacity:
    label: Прозрачность
    control: number
  rotate:
    label: Поворот (deg)
    control: number
  size:
    label: Размер (px)
    control: number
</studio>
