import type { QueryClient } from '@tanstack/vue-query'
import { createRouter, createWebHistory, type Router } from 'vue-router'

import { loadSession } from '@/api/session'
import { i18n } from '@/i18n'

import { decide } from './guards'

export function createAppRouter(queryClient: QueryClient): Router {
  const router = createRouter({
    history: createWebHistory(),
    scrollBehavior: () => ({ top: 0 }),
    routes: [
      { path: '/', redirect: { name: 'dashboard' } },
      {
        path: '/sign-in',
        name: 'sign-in',
        component: () => import('@/pages/SignInPage.vue'),
        meta: { titleKey: 'pages.signIn.title', guestOnly: true },
      },
      {
        path: '/register',
        name: 'register',
        component: () => import('@/pages/RegisterPage.vue'),
        meta: { titleKey: 'pages.register.title', guestOnly: true },
      },
      {
        path: '/confirm-email',
        name: 'confirm-email',
        component: () => import('@/pages/ConfirmEmailPage.vue'),
        meta: { titleKey: 'pages.confirmEmail.title' },
      },
      {
        path: '/forgot-password',
        name: 'forgot-password',
        component: () => import('@/pages/ForgotPasswordPage.vue'),
        meta: { titleKey: 'pages.forgotPassword.title', guestOnly: true },
      },
      {
        path: '/reset-password',
        name: 'reset-password',
        component: () => import('@/pages/ResetPasswordPage.vue'),
        meta: { titleKey: 'pages.resetPassword.title' },
      },
      {
        path: '/accept-invitation',
        name: 'accept-invitation',
        component: () => import('@/pages/AcceptInvitationPage.vue'),
        meta: { titleKey: 'pages.acceptInvitation.title' },
      },
      {
        path: '/staff/two-factor',
        name: 'two-factor-setup',
        component: () => import('@/pages/TwoFactorSetupPage.vue'),
        meta: { titleKey: 'pages.twoFactorSetup.title', requiresAuth: true },
      },
      {
        // The same page for adults and parents, who may turn two-step sign-in on (children are refused by the API).
        path: '/account/security',
        name: 'security',
        component: () => import('@/pages/TwoFactorSetupPage.vue'),
        meta: { titleKey: 'pages.twoFactorSetup.title', requiresAuth: true },
      },
      {
        path: '/dashboard',
        name: 'dashboard',
        component: () => import('@/pages/DashboardPage.vue'),
        meta: { titleKey: 'pages.dashboard.title', requiresAuth: true },
      },
      {
        path: '/children/new',
        name: 'add-child',
        component: () => import('@/pages/AddChildPage.vue'),
        meta: { titleKey: 'pages.addChild.title', requiresAuth: true, requiresGuardian: true },
      },
      {
        path: '/children/:id/pin',
        name: 'reset-child-pin',
        component: () => import('@/pages/ResetChildPinPage.vue'),
        meta: { titleKey: 'pages.resetChildPin.title', requiresAuth: true, requiresGuardian: true },
        props: true,
      },
      {
        path: '/courses',
        name: 'catalogue',
        component: () => import('@/pages/learn/CataloguePage.vue'),
        meta: { titleKey: 'pages.catalogue.title', requiresAuth: true },
      },
      {
        path: '/courses/:courseId',
        name: 'course',
        component: () => import('@/pages/learn/CourseDetailPage.vue'),
        meta: { titleKey: 'pages.course.title', requiresAuth: true },
        props: true,
      },
      {
        path: '/learn',
        name: 'my-learning',
        component: () => import('@/pages/learn/MyLearningPage.vue'),
        meta: { titleKey: 'pages.myLearning.title', requiresAuth: true },
      },
      {
        path: '/learn/:enrolmentId/:itemId?',
        name: 'lesson',
        component: () => import('@/pages/learn/LessonPage.vue'),
        meta: { titleKey: 'pages.lesson.title', requiresAuth: true },
        props: true,
      },
      {
        path: '/admin/courses',
        name: 'admin-courses',
        component: () => import('@/pages/admin/CoursesPage.vue'),
        meta: { titleKey: 'pages.admin.courses.title', requiresAuth: true, requiresAdmin: true },
      },
      {
        path: '/admin/courses/:courseId',
        name: 'admin-course',
        component: () => import('@/pages/admin/CoursePage.vue'),
        meta: { titleKey: 'pages.admin.course.title', requiresAuth: true, requiresAdmin: true },
        props: true,
      },
      {
        path: '/admin/versions/:versionId',
        name: 'admin-builder',
        component: () => import('@/pages/admin/CourseBuilderPage.vue'),
        meta: { titleKey: 'pages.admin.builder.title', requiresAuth: true, requiresAdmin: true },
        props: true,
      },
      {
        path: '/admin/versions/:versionId/preview',
        name: 'admin-preview',
        component: () => import('@/pages/admin/LearnerPreviewPage.vue'),
        meta: { titleKey: 'pages.admin.preview.title', requiresAuth: true, requiresAdmin: true },
        props: true,
      },
      ...(import.meta.env.DEV || import.meta.env.VITE_DESIGN_SYSTEM === 'true'
        ? [
            {
              path: '/design-system',
              name: 'design-system',
              component: () => import('@/design/DesignSystemPage.vue'),
              meta: { titleKey: 'designSystem.title' },
            },
          ]
        : []),
      {
        path: '/:pathMatch(.*)*',
        name: 'not-found',
        component: () => import('@/pages/NotFoundPage.vue'),
        meta: { titleKey: 'pages.notFound.title' },
      },
    ],
  })

  router.beforeEach(async (to) => {
    const needsSession =
      to.meta.requiresAuth || to.meta.guestOnly || to.meta.requiresGuardian || to.meta.requiresAdmin
    return needsSession ? decide(to, await loadSession(queryClient)) : true
  })

  router.afterEach((to) => {
    const t = i18n.global.t
    const page = to.meta.titleKey ? t(to.meta.titleKey) : ''
    document.title = page ? t('app.titleWithPage', { page }) : t('app.name')
  })

  return router
}
