<script setup lang="ts">
import { computed } from 'vue'
import BentoImage from './BentoImage.vue'

export type BentoCardVariant =
  | 'kpi'
  | 'image-top'
  | 'image-side'
  | 'hero'
  | 'chip'
  | 'rbac'
  | 'battery'

const props = withDefaults(
  defineProps<{
    variant: BentoCardVariant
    eyebrow?: string
    eyebrowColor?: string
    title?: string
    subtitle?: string
    badge?: string
    oldValue?: string
    kpiValue?: string
    imgId?: string
    imgSrc?: string
    imgAlt?: string
    imgMaxHeight?: string
    imgClass?: string
  }>(),
  {
    eyebrow: '',
    eyebrowColor: '#0E7683',
    title: '',
    subtitle: '',
    badge: '',
    oldValue: '',
    kpiValue: '',
    imgId: '',
    imgSrc: '',
    imgAlt: '',
    imgMaxHeight: undefined,
    imgClass: '',
  },
)

const formatLines = (val?: string) => (val ?? '').replace(/\\n/g, '\n')

const formattedTitle = computed(() => formatLines(props.title))
const formattedKpi = computed(() => formatLines(props.kpiValue))
const hasEyebrow = computed(() => Boolean(props.eyebrow))
</script>

<template>
  <!-- 1. KPI Card -->
  <div
    v-if="variant === 'kpi'"
    class="bento-tile bento-tile--soft-green h-full w-full"
  >
    <div class="flex items-center justify-between gap-1">
      <span class="bento-eyebrow" :style="{ color: eyebrowColor }">{{ eyebrow }}</span>
      <span v-if="oldValue" class="text-[9.5px] font-semibold text-[#596068] line-through">{{ oldValue }}</span>
    </div>
    <div class="bento-kpi bento-grad-text bento-grad-sber text-[28px] whitespace-nowrap">{{ kpiValue }}</div>
    <div v-if="subtitle" class="bento-label text-[10px]">{{ subtitle }}</div>
  </div>

  <!-- 2. Image Top Card (OCR badge, OTP sheet, Langfuse, Grafana) -->
  <div
    v-else-if="variant === 'image-top'"
    class="bento-tile h-full w-full"
    :class="{ '!pb-0': hasEyebrow }"
  >
    <div v-if="hasEyebrow" class="shrink-0">
      <span class="bento-eyebrow" :style="{ color: eyebrowColor }">{{ eyebrow }}</span>
      <div class="bento-title-sm mt-0.5 whitespace-pre-line">{{ formattedTitle }}</div>
    </div>
    <div v-else class="flex items-center justify-between gap-1">
      <span class="bento-title-sm text-[11.5px] leading-tight whitespace-pre-line">{{ formattedTitle }}</span>
    </div>
    <div
      class="flex-1 min-h-0 flex items-end justify-center overflow-hidden select-none"
      :class="hasEyebrow ? 'mt-2' : 'pt-1'"
    >
      <BentoImage
        v-if="imgSrc"
        :id="imgId"
        :src="imgSrc"
        :alt="imgAlt || formattedTitle"
        :max-height="imgMaxHeight"
        :img-class="imgClass"
      />
    </div>
  </div>

  <!-- 3. Image Side Card (What-If Scenarios) -->
  <div
    v-else-if="variant === 'image-side'"
    class="bento-tile h-full w-full"
  >
    <div class="flex items-center justify-between gap-2 h-full">
      <div class="flex flex-col justify-between h-full shrink-0">
        <span v-if="eyebrow" class="bento-eyebrow" :style="{ color: eyebrowColor }">{{ eyebrow }}</span>
        <div class="bento-title-sm text-[13px] leading-snug whitespace-pre-line">{{ formattedTitle }}</div>
        <span v-if="subtitle" class="bento-label text-[9.5px]">{{ subtitle }}</span>
      </div>
      <div class="flex-1 min-w-0 h-full flex items-center justify-end overflow-hidden select-none">
        <BentoImage
          v-if="imgSrc"
          :id="imgId"
          :src="imgSrc"
          :alt="imgAlt || formattedTitle"
          :max-height="imgMaxHeight"
          :img-class="imgClass"
        />
      </div>
    </div>
  </div>

  <!-- 4. Hero Center Card (SberBusiness AI) -->
  <div
    v-else-if="variant === 'hero'"
    class="bento-tile bento-tile--center h-full w-full !pb-0 !pt-3.5 !px-3"
    style="background: linear-gradient(180deg, #FFFFFF 0%, #EAF4F6 100%); border-color: rgba(14, 118, 131, 0.24);"
  >
    <div
      v-if="badge"
      class="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full text-white text-[10.5px] font-bold shadow-sm shrink-0"
      style="background: var(--bento-grad-sber);"
    >
      <svg class="w-3 h-3 shrink-0" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 3l1.9 5.8H20l-4.9 3.6 1.9 5.8L12 14.6l-5 3.6 1.9-5.8L4 8.8h6.1z" /></svg>
      <span>{{ badge }}</span>
    </div>
    <div class="text-[11.5px] font-bold text-[#1F1F22] mt-1.5 shrink-0 whitespace-pre-line">{{ formattedTitle }}</div>
    <div class="flex-1 min-h-0 w-full flex items-end justify-center mt-2 overflow-hidden select-none">
      <BentoImage
        v-if="imgSrc"
        :id="imgId"
        :src="imgSrc"
        :alt="imgAlt || formattedTitle"
        :max-height="imgMaxHeight"
        :img-class="imgClass"
      />
    </div>
  </div>

  <!-- 5. Chip Card (On-Premise GPU) -->
  <div
    v-else-if="variant === 'chip'"
    class="bento-tile bento-tile--center h-full w-full"
    style="background: #FFFFFF; border-color: #DBE8EC;"
  >
    <div class="bento-chip-wrap my-1">
      <div class="bento-chip-core px-5 py-3.5 text-center">
        <span class="text-[9.5px] font-bold uppercase tracking-widest text-[#21A19A]">{{ eyebrow }}</span>
        <span class="text-[14.5px] font-extrabold tracking-tight text-white mt-0.5 leading-tight whitespace-pre-line">{{ formattedKpi }}</span>
      </div>
    </div>
    <div class="mt-3 flex flex-col items-center gap-1">
      <div class="text-[12px] font-extrabold text-[#1F1F22]">{{ formattedTitle }}</div>
      <div v-if="badge" class="inline-flex items-center gap-1 px-2.5 py-0.5 rounded-full bg-[#E6F5EE] text-[#0B7A43] text-[9.5px] font-bold">
        <svg class="w-2.5 h-2.5 shrink-0" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="11" width="18" height="11" rx="2" ry="2"/><path d="M7 11V7a5 5 0 0 1 10 0v4"/></svg>
        <span>{{ badge }}</span>
      </div>
    </div>
  </div>

  <!-- 6. RBAC Card -->
  <div
    v-else-if="variant === 'rbac'"
    class="bento-tile h-full w-full"
  >
    <div class="flex items-center justify-between gap-2">
      <span class="bento-eyebrow" :style="{ color: eyebrowColor }">{{ eyebrow }}</span>
      <svg class="w-4 h-4 text-[#0E7683] shrink-0" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"/></svg>
    </div>
    <div class="bento-title-sm text-[14px]">{{ formattedTitle }}</div>
    <div v-if="subtitle" class="bento-label text-[10px]">{{ subtitle }}</div>
  </div>

  <!-- 7. Battery / Safety Pill Card -->
  <div
    v-else-if="variant === 'battery'"
    class="bento-tile bento-tile--center h-full w-full"
  >
    <div class="bento-battery-pill text-[13px] whitespace-nowrap">{{ formattedTitle }}</div>
    <div v-if="subtitle" class="bento-label text-[10px] mt-1.5">{{ subtitle }}</div>
  </div>
</template>
