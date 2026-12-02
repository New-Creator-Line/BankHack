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
      <!-- Outer Security Ring -->
      <circle cx="120" cy="120" r="96" stroke="currentColor" stroke-width="1.25" stroke-dasharray="4 6" stroke-opacity="0.4" />
      <!-- Outer Shield -->
      <path
        d="M120 28L46 58V114C46 162.5 77.6 204.2 120 216C162.4 204.2 194 162.5 194 114V58L120 28Z"
        fill="currentColor"
        fill-opacity="0.08"
        stroke="currentColor"
        stroke-width="3"
        stroke-linejoin="round"
      />
      <!-- Inner Shield Contour -->
      <path
        d="M120 46L62 69.5V114C62 153.2 87.2 187.4 120 198C152.8 187.4 178 153.2 178 114V69.5L120 46Z"
        fill="currentColor"
        fill-opacity="0.06"
        stroke="currentColor"
        stroke-width="1.75"
        stroke-linejoin="round"
        stroke-opacity="0.55"
      />
      <!-- Lock / OTP Core -->
      <rect x="94" y="108" width="52" height="40" rx="10" fill="currentColor" fill-opacity="0.16" stroke="currentColor" stroke-width="2.5" />
      <path d="M104 108V94C104 85.1634 111.163 78 120 78C128.837 78 136 85.1634 136 94V108" stroke="currentColor" stroke-width="2.5" stroke-linecap="round" />
      <!-- Verified Checkmark inside Lock -->
      <path d="M111 128L117.5 134.5L130 121.5" stroke="currentColor" stroke-width="2.8" stroke-linecap="round" stroke-linejoin="round" />
    </svg>
  </div>
</template>

<studio lang="yaml">
description: Декоративный векторный щит безопасности с замком и галочкой
category: Background Vectors
snippet: |
  <v-drag pos="680,260,260,_">
    <BgShield :size="240" :opacity="0.08" :rotate="-10" />
  </v-drag>
preview: <BgShield :size="96" :opacity="0.55" :rotate="-8" />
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
