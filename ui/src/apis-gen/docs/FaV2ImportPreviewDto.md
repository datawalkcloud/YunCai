
# FaV2ImportPreviewDto


## Properties

Name | Type
------------ | -------------
`rows` | [Array&lt;FaV2ImportRowResultDto&gt;](FaV2ImportRowResultDto.md)
`added` | number
`unchanged` | number
`conflicted` | number
`incomplete` | number
`errors` | [Array&lt;FaV2RowError&gt;](FaV2RowError.md)
`cards` | [Array&lt;FaV2OpeningCardInput&gt;](FaV2OpeningCardInput.md)

## Example

```typescript
import type { FaV2ImportPreviewDto } from ''

// TODO: Update the object below with actual values
const example = {
  "rows": null,
  "added": null,
  "unchanged": null,
  "conflicted": null,
  "incomplete": null,
  "errors": null,
  "cards": null,
} satisfies FaV2ImportPreviewDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2ImportPreviewDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


