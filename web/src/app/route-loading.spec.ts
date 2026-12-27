import { Component, input, resource } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Routes, RouterOutlet, provideRouter, withComponentInputBinding, withRouterResources } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

const slow = <T>(value: T) => new Promise<T>((done) => setTimeout(() => done(value), 300));

@Component({ imports: [RouterOutlet], template: `<h2>{{ title() }}</h2><router-outlet />` })
class BookPage {
  readonly title = input('');
}

@Component({ template: `<p>{{ rating() }}</p>` })
class BookRating {
  readonly rating = input(0);
}

const withResolvers: Routes = [
  {
    path: 'books/:isbn',
    component: BookPage,
    resolve: { title: () => slow('Dune') },
    children: [{ path: 'rating', component: BookRating, resolve: { rating: () => slow(4.3) } }]
  }
];

const withResources: Routes = [
  {
    path: 'books/:isbn',
    component: BookPage,
    resources: (ctx) => ({
      title: resource({ params: () => ctx.params()['isbn'], loader: () => slow('Dune') })
    }),
    children: [
      {
        path: 'rating',
        component: BookRating,
        resources: (ctx) => ({
          rating: resource({ params: () => ctx.params()['isbn'], loader: () => slow(4.3) })
        })
      }
    ]
  }
];

async function navigationTime(routes: Routes): Promise<number> {
  TestBed.configureTestingModule({
    providers: [provideRouter(routes, withComponentInputBinding(), withRouterResources())]
  });
  const harness = await RouterTestingHarness.create();
  const start = performance.now();
  await harness.navigateByUrl('/books/9780441172719/rating');
  expect(harness.routeNativeElement?.textContent).toContain('4.3');
  return performance.now() - start;
}

describe('route loading', () => {
  it('runs parent and child resolvers one after the other', async () => {
    expect(await navigationTime(withResolvers)).toBeGreaterThan(550);
  });

  it('runs parent and child resources in parallel', async () => {
    expect(await navigationTime(withResources)).toBeLessThan(500);
  });
});
